using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace RightDock.Data
{
    internal sealed class AutoBackupResult
    {
        /// <summary>False when today's backup was already there, or when it failed.</summary>
        internal bool Created { get; set; }

        internal string Path { get; set; }

        /// <summary>True when the chosen folder could not be used and the default one was.</summary>
        internal bool UsedFallback { get; set; }

        internal string Error { get; set; }
    }

    /// <summary>
    /// One backup file a day, named by date, keeping the newest seven. Only files with exactly
    /// that name are ever deleted, so backups made by hand can live in the same folder.
    /// </summary>
    internal static class AutoBackup
    {
        internal const int Keep = 7;
        private const string Prefix = "RightDock-auto-";
        private const string DateFormat = "yyyy-MM-dd";

        internal static string PathFor(string folder, DateTime day)
        {
            return Path.Combine(folder, Prefix + day.ToString(DateFormat, CultureInfo.InvariantCulture) + ".zip");
        }

        /// <summary>The automatic backups in a folder, newest first. Empty when it cannot be read.</summary>
        internal static List<string> List(string folder)
        {
            try
            {
                if (!Directory.Exists(folder)) return new List<string>();
                return Directory.GetFiles(folder, Prefix + "*.zip")
                    .Where(path => DateOf(path).HasValue)
                    .OrderByDescending(path => DateOf(path))
                    .ToList();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return new List<string>();
            }
        }

        internal static DateTime? DateOf(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path) ?? string.Empty;
            if (!name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;

            return DateTime.TryParseExact(name.Substring(Prefix.Length), DateFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime day) ? day : (DateTime?)null;
        }

        internal static AutoBackupResult Run(string folder, string fallbackFolder, DateTime now, Action<string> write)
        {
            try
            {
                return RunIn(folder, now, write);
            }
            catch (Exception ex)
            {
                if (string.Equals(folder, fallbackFolder, StringComparison.OrdinalIgnoreCase))
                {
                    return new AutoBackupResult { Error = ex.Message };
                }

                try
                {
                    AutoBackupResult rescued = RunIn(fallbackFolder, now, write);
                    rescued.UsedFallback = true;
                    return rescued;
                }
                catch (Exception second)
                {
                    return new AutoBackupResult { Error = second.Message };
                }
            }
        }

        private static AutoBackupResult RunIn(string folder, DateTime now, Action<string> write)
        {
            Directory.CreateDirectory(folder);

            string target = PathFor(folder, now);
            if (File.Exists(target)) return new AutoBackupResult { Path = target };

            // Written under another name first: a crash or a full disk never leaves a broken file
            // that looks like today's backup.
            string temporary = target + ".tmp";
            try
            {
                write(temporary);
                File.Move(temporary, target, true);
            }
            catch
            {
                TryDelete(temporary);
                throw;
            }

            foreach (string old in List(folder).Skip(Keep)) TryDelete(old);
            return new AutoBackupResult { Created = true, Path = target };
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Services.Log.Error("Could not delete an old automatic backup.", ex);
            }
        }
    }
}
