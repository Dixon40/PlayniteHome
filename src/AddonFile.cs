using System;
using System.IO;
using System.Linq;
using Playnite.SDK;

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

        // Installiert und eingeschaltet? Deaktivierte Addons laedt Playnite nicht, ihre Dateien bleiben aber liegen
        public static bool IsActive(IPlayniteAPI api, string id)
        {
            var addon = new Guid(id);
            return api.Addons.Plugins.Any(x => x != null && x.Id == addon);
        }
    }
}
