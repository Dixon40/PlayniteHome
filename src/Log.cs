using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Playnite.SDK;

namespace PlayniteHome
{
    // Eigene Logdatei von Playnite Home. Warnungen und Fehler landen zusaetzlich in der extensions.log
    internal static class Log
    {
        private const long MaxBytes = 512 * 1024;
        private static readonly object sync = new object();
        private static readonly ILogger playnite = LogManager.GetLogger();
        private static string file;

        public static string FilePath
        {
            get { return file; }
        }

        public static void Init(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                file = Path.Combine(folder, "playnitehome.log");
            }
            catch (Exception ex)
            {
                playnite.Warn(ex, "Playnite Home: Logdatei nicht verfuegbar");
            }
        }

        public static void Info(string message)
        {
            Write("INFO ", message, null);
        }

        public static void Warn(string message)
        {
            playnite.Warn(message);
            Write("WARN ", message, null);
        }

        public static void Warn(Exception ex, string message)
        {
            playnite.Warn(ex, message);
            Write("WARN ", message, ex);
        }

        public static void Error(Exception ex, string message)
        {
            playnite.Error(ex, message);
            Write("ERROR", message, ex);
        }

        public static void Open()
        {
            if (file == null || !File.Exists(file))
            {
                return;
            }

            try
            {
                Process.Start("notepad.exe", "\"" + file + "\"");
            }
            catch (Exception ex)
            {
                Warn(ex, "Logdatei nicht geoeffnet");
            }
        }

        private static void Write(string level, string message, Exception ex)
        {
            if (file == null)
            {
                return;
            }

            try
            {
                var text = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + level + " " + message;
                if (ex != null)
                {
                    text += Environment.NewLine + ex;
                }

                // Benutzername nicht mitschreiben, das Log wird gern in Issues eingefuegt
                var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                if (!string.IsNullOrEmpty(profile))
                {
                    text = text.Replace(profile, "%USERPROFILE%");
                }

                lock (sync)
                {
                    var info = new FileInfo(file);
                    if (info.Exists && info.Length > MaxBytes)
                    {
                        var old = file + ".old";
                        File.Delete(old);
                        File.Move(file, old);
                    }

                    File.AppendAllText(file, text + Environment.NewLine, Encoding.UTF8);
                }
            }
            catch (IOException)
            {
                // Das Log darf Playnite Home nie stoeren
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
