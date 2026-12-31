using System.IO;

namespace PlayniteHome
{
    // Dateien anderer Addons lesen, ohne sie zu sperren: Das Addon kann waehrenddessen speichern
    internal static class AddonFile
    {
        public static string Read(string path)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(stream))
            {
                return reader.ReadToEnd();
            }
        }
    }
}
