// Mode d'emploi (F1) et « À propos », plus l'icône de l'application.

using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MiroirEcran
{
    internal static class AppIcon
    {
        // L'icône est une ressource de l'exécutable (MiroirEcran.ico).
        public static Icon Get(int size)
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MiroirEcran.ico"))
                {
                    if (stream != null) return new Icon(stream, size, size);
                }
            }
            catch { }
            return SystemIcons.Application;
        }
    }

    internal class HelpForm : Form
    {
        static HelpForm current;

        readonly RichTextBox rtb;
        readonly Font fTitle;
        readonly Font fHead;
        readonly Font fText;

        HelpForm(string title)
        {
            Text = title;
            Icon = AppIcon.Get(32);
            Font = new Font("Segoe UI", 9f);
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            StartPosition = FormStartPosition.Manual;
            MinimizeBox = false;
            ShowInTaskbar = false;
            fTitle = new Font("Segoe UI", 13f, FontStyle.Bold);
            fHead = new Font("Segoe UI", 10f, FontStyle.Bold);
            fText = new Font("Segoe UI", 9.5f);

            Button fermer = new Button { Text = "Fermer", Dock = DockStyle.Bottom, Height = 34 };
            fermer.Click += delegate { Close(); };
            rtb = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = SystemColors.Window,
                DetectUrls = false,
                ScrollBars = RichTextBoxScrollBars.Vertical
            };
            Panel panel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16, 12, 8, 8),
                BackColor = SystemColors.Window
            };
            panel.Controls.Add(rtb);
            Controls.Add(panel);
            Controls.Add(fermer);
            AcceptButton = fermer;
            CancelButton = fermer;
            KeyPreview = true;
        }

        // Titre, intertitre, paragraphe.
        void T(string s) { Add(s, fTitle, Color.FromArgb(29, 78, 216)); }
        void H(string s) { Add("\n" + s, fHead, Color.FromArgb(30, 41, 59)); }
        void P(string s) { Add(s, fText, Color.Black); }

        void Add(string s, Font f, Color c)
        {
            rtb.SelectionStart = rtb.TextLength;
            rtb.SelectionFont = f;
            rtb.SelectionColor = c;
            rtb.AppendText(s + "\n");
        }

        // Une seule fenêtre d'aide à la fois, centrée sur l'écran source.
        static void Open(HelpForm f, IWin32Window owner, Screen where)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = f;
            f.Load += delegate { MainForm.CenterOn(f, where); };
            f.rtb.SelectionStart = 0;
            if (owner != null) f.Show(owner);
            else f.Show();
            f.Activate();
        }

        public static void ShowGuide(IWin32Window owner, Screen where)
        {
            HelpForm f = new HelpForm("Mode d'emploi — Miroir d'écran");
            f.ClientSize = new Size(540, 560);
            f.T("Miroir d'écran");
            f.P("Dupliquer l'écran sur un vidéoprojecteur ou un 2e écran, en gardant la résolution native de chacun.");
            f.H("Pourquoi ce logiciel ?");
            f.P("En mode « Dupliquer », Windows n'utilise qu'un seul bureau, donc une seule résolution pour les deux écrans. Si les écrans sont différents (portable en 1920 × 1080, vidéoprojecteur en 1024 × 768…), l'un des deux est flou, déformé ou entouré de bandes noires.");
            f.H("Comment ça marche ?");
            f.P("Miroir d'écran passe Windows en mode « Étendre » : chaque écran retrouve sa résolution native. Il recopie ensuite en continu l'écran source sur l'écran de recopie, avec une mise à l'échelle lissée faite par la carte graphique. Le résultat ressemble au Dupliquer, en net sur les deux écrans : le texte reste lisible et les traits fins ne disparaissent pas.");
            f.H("Utilisation");
            f.P("1.  Branchez le 2e écran ou le vidéoprojecteur.");
            f.P("2.  Choisissez l'écran source (celui où vous travaillez) et l'écran de recopie.");
            f.P("3.  Cliquez sur « Dupliquer » (ou Ctrl + Alt + M). Le changement de mode prend 2 à 3 secondes. Si le 2e écran est éteint, le logiciel attend qu'il s'allume.");
            f.P("4.  Pour finir : « Arrêter la recopie » (Windows reste en Étendre) ou « Revenir au Dupliquer Windows » (retour à la normale).");
            f.H("Options");
            f.P("•  Conserver les proportions : l'image n'est pas déformée, des bandes noires peuvent apparaître.");
            f.P("•  Étirer : l'image remplit tout l'écran de recopie, quitte à être un peu déformée.");
            f.P("•  Afficher le curseur : la souris est visible sur la recopie.");
            f.P("•  Bloquer la souris : le curseur ne peut pas partir sur l'écran de recopie.");
            f.P("•  Dupliquer automatiquement : la recopie démarre dès l'ouverture du logiciel.");
            f.P("•  Lancer avec Windows : le logiciel démarre à l'ouverture de session, dans la zone de notification (près de l'horloge).");
            f.H("Raccourcis");
            f.P("Ctrl + Alt + M : dupliquer / arrêter, depuis n'importe quelle application.");
            f.P("F1 : ce mode d'emploi.");
            f.P("Double-clic sur l'icône près de l'horloge : rouvrir les réglages.");
            f.H("Bon à savoir");
            f.P("•  2e écran éteint au démarrage du PC : le logiciel attend, puis lance la recopie dès que l'écran s'allume.");
            f.P("•  Écran débranché, éteint puis rallumé, ou résolution modifiée : la recopie reprend toute seule.");
            f.P("•  « Arrêter la recopie » (ou « Annuler l'attente ») désactive cette reprise automatique.");
            f.P("•  Une application qui s'ouvre sur l'écran de recopie (beaucoup rouvrent là où on les a fermées) est ramenée sur l'écran source : sinon, cachée sous la recopie, elle ne serait visible nulle part.");
            f.P("•  Certaines vidéos protégées (Netflix, DRM…) peuvent apparaître en noir sur la recopie : c'est une protection de Windows.");
            f.P("•  Réduire la fenêtre la range dans la zone de notification ; la recopie continue.");
            f.P("•  Les réglages sont enregistrés dans %APPDATA%\\MiroirEcran\\config.ini.");
            f.P("•  En cas de problème, le journal %APPDATA%\\MiroirEcran\\journal.txt indique ce qui s'est passé (écrans détectés, démarrage et arrêt de la recopie, erreurs).");
            Open(f, owner, where);
        }

        public static void ShowAbout(IWin32Window owner, Screen where)
        {
            HelpForm f = new HelpForm("À propos");
            f.ClientSize = new Size(400, 230);
            f.FormBorderStyle = FormBorderStyle.FixedDialog;
            f.MaximizeBox = false;
            f.T("Miroir d'écran");
            f.P("Version 1.3 — Windows 10 / 11");
            f.P("");
            f.P("Duplique l'affichage en conservant la résolution native de chaque écran.");
            f.P("");
            f.P("Un seul fichier, sans installation. Aucune donnée n'est envoyée sur Internet.");
            Open(f, owner, where);
        }
    }
}
