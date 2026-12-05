using System;
using System.Globalization;
using System.IO;
using System.Threading;

namespace Aevareth.Core
{
    /// <summary>Retries only the atomic replacement; the prepared document and backup stay owned by the caller.</summary>
    internal static class JourneyFileReplacement
    {
        internal const int AutosaveBackupCount = 3;

        internal static string AutosaveBackupPath(string path, int index) =>
            path + ".backup-autosave-" + index.ToString(CultureInfo.InvariantCulture);

        /// <summary>Only these three owned slots rotate. Historical and explicit backups are never swept.</summary>
        internal static void BackupAutosave(string path)
        {
            for (int index = AutosaveBackupCount; index > 1; index--)
            {
                string previous = AutosaveBackupPath(path, index - 1);
                if (File.Exists(previous)) CopyAtomic(previous, AutosaveBackupPath(path, index));
            }
            CopyAtomic(path, AutosaveBackupPath(path, 1));
        }

        internal static string BackupRetained(string path, string reason)
        {
            string backup = path + ".backup-" + reason + "-" +
                DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N");
            CopyAtomic(path, backup);
            return backup;
        }

        internal static string TemporarySiblingPath(string path) =>
            Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, ".tmp-" + Guid.NewGuid().ToString("N"));

        internal static void CopyAtomic(string source, string destination)
        {
            string temporary = TemporarySiblingPath(destination);
            try
            {
                using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    input.CopyTo(output);
                    output.Flush(true);
                }
                if (File.Exists(destination)) ReplaceExisting(temporary, destination);
                else File.Move(temporary, destination);
            }
            catch (PlatformNotSupportedException exception)
            { throw new IOException("Atomic backup replacement is unavailable. The previous journey has been preserved.", exception); }
            finally
            {
                try { if (File.Exists(temporary)) File.Delete(temporary); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static void ReplaceExisting(string temporaryPath, string destinationPath)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    File.Replace(temporaryPath, destinationPath, null);
                    return;
                }
                catch (IOException exception) when (attempt < 8 && IsTemporaryWindowsLock(exception))
                {
                    // These failures retain both filenames. Cap individual waits and the 1.58 second retry window.
                    Thread.Sleep(Math.Min(320, 20 << attempt));
                }
            }
        }

        private static bool IsTemporaryWindowsLock(IOException exception) =>
            exception.HResult == unchecked((int)0x80070020) || // Sharing violation.
            exception.HResult == unchecked((int)0x80070021) || // Lock violation.
            exception.HResult == unchecked((int)0x80070497);   // Unable to remove the replaced file.
    }
}
