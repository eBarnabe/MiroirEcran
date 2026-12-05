// Journal : %APPDATA%\MiroirEcran\journal.txt (écrans, démarrages et arrêts de la recopie,
// méthode de recopie utilisée, erreurs…), pour comprendre un problème après coup.
// Limité à environ 256 Ko : au-delà, il repart de zéro.
// La variable d'environnement MIROIR_DIAG peut désigner un autre fichier (essais).

using System;
using System.IO;

namespace MiroirEcran
{
    internal static class Diag
    {
        static readonly string variable = Environment.GetEnvironmentVariable("MIROIR_DIAG");
        static readonly string fichier = !string.IsNullOrEmpty(variable) ? variable
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiroirEcran", "journal.txt");

        public static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(fichier));
                var info = new FileInfo(fichier);
                if (info.Exists && info.Length > 256 * 1024) info.Delete();
                File.AppendAllText(fichier, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine);
            }
            catch { }
        }
    }
}
