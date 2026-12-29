using System;
using System.IO;
using System.Linq;

namespace Marigold
{
    internal static class QuickStartOffer
    {
        private const string Marker = "quick-start.seen";

        public static bool ShouldOffer(string root)
        {
            // A profile, a backup or a nested layout can be the only sign of an
            // existing install. Do not open or attempt to repair any of them here.
            try
            {
                return !Directory.EnumerateFileSystemEntries(root).Any();
            }
            catch (DirectoryNotFoundException)
            {
                return !File.Exists(root);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }

        // Called only once the screen has opened. Closing or skipping needs no save.
        public static bool TryMarkSeen(string root)
        {
            try
            {
                string marker = Path.Combine(root, Marker);
                if (File.Exists(marker)) return true;
                Directory.CreateDirectory(root);
                using (File.Open(marker, FileMode.CreateNew, FileAccess.Write)) { }
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return false;
            }
        }
    }
}
