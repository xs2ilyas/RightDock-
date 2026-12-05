using System;
using System.Collections.Generic;
using RightDock.Modules;
using RightDock.Services;

namespace RightDock.Data
{
    internal sealed class ClipboardEntry
    {
        internal string Id { get; set; }

        internal string Content { get; set; } = string.Empty;

        internal bool IsPinned { get; set; }

        internal DateTime CreatedUtc { get; set; }
    }

    internal sealed class ClipboardStore
    {
        internal const int DefaultHistoryLimit = 100;
        internal const int MinHistoryLimit = 10;
        internal const int MaxHistoryLimit = 500;

        private readonly Database _database;

        internal ClipboardStore(Database database)
        {
            _database = database;
        }

        internal List<ClipboardEntry> Query(string search, int max)
        {
            var items = new List<ClipboardEntry>();
            if (_database == null || !_database.IsAvailable) return items;

            max = Math.Max(1, Math.Min(MaxHistoryLimit, max));
            string trimmed = (search ?? string.Empty).Trim();

            try
            {
                List<Dictionary<string, object>> rows = trimmed.Length == 0
                    ? _database.Query(
                        @"SELECT EntryId, Content, IsPinned, CreatedUtc
                          FROM ClipboardHistory
                          ORDER BY IsPinned DESC, CreatedUtc DESC
                          LIMIT @max",
                        Database.Param("@max", max))
                    : _database.Query(
                        @"SELECT EntryId, Content, IsPinned, CreatedUtc
                          FROM ClipboardHistory
                          WHERE Content LIKE @pattern ESCAPE '\'
                          ORDER BY IsPinned DESC, CreatedUtc DESC
                          LIMIT @max",
                        Database.Param("@pattern", "%" + ModuleUtil.EscapeLike(trimmed) + "%"),
                        Database.Param("@max", max));

                foreach (Dictionary<string, object> row in rows)
                {
                    items.Add(Read(row));
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not query clipboard history.", ex);
            }

            return items;
        }

        internal int Count()
        {
            if (_database == null || !_database.IsAvailable) return 0;

            try
            {
                object value = _database.Scalar("SELECT COUNT(*) FROM ClipboardHistory;");
                return value == null ? 0 : Convert.ToInt32(value);
            }
            catch (Exception ex)
            {
                Log.Error("Could not count clipboard history.", ex);
                return 0;
            }
        }

        internal ClipboardEntry Latest()
        {
            if (_database == null || !_database.IsAvailable) return null;

            try
            {
                List<Dictionary<string, object>> rows = _database.Query(
                    @"SELECT EntryId, Content, IsPinned, CreatedUtc
                      FROM ClipboardHistory
                      ORDER BY CreatedUtc DESC
                      LIMIT 1");
                return rows.Count == 0 ? null : Read(rows[0]);
            }
            catch (Exception ex)
            {
                Log.Error("Could not read the latest clipboard entry.", ex);
                return null;
            }
        }

        internal ClipboardEntry Add(string content, int historyLimit)
        {
            if (string.IsNullOrEmpty(content) || _database == null || !_database.IsAvailable) return null;

            var entry = new ClipboardEntry
            {
                Id = ModuleUtil.NewId(),
                Content = content,
                IsPinned = false,
                CreatedUtc = DateTime.UtcNow,
            };

            try
            {
                _database.Execute(
                    @"INSERT INTO ClipboardHistory (EntryId, Content, IsPinned, CreatedUtc)
                      VALUES (@id, @content, 0, @now);",
                    Database.Param("@id", entry.Id),
                    Database.Param("@content", entry.Content),
                    Database.Param("@now", ModuleUtil.Iso(entry.CreatedUtc)));

                EnforceLimit(historyLimit);
                return entry;
            }
            catch (Exception ex)
            {
                Log.Error("Could not store a clipboard entry.", ex);
                return null;
            }
        }

        internal bool SetPinned(string entryId, bool pinned)
        {
            if (string.IsNullOrWhiteSpace(entryId) || _database == null || !_database.IsAvailable) return false;

            try
            {
                return _database.Execute(
                    "UPDATE ClipboardHistory SET IsPinned = @pinned WHERE EntryId = @id;",
                    Database.Param("@pinned", pinned ? 1 : 0),
                    Database.Param("@id", entryId)) > 0;
            }
            catch (Exception ex)
            {
                Log.Error("Could not change a clipboard entry pin.", ex);
                return false;
            }
        }

        internal bool Delete(string entryId)
        {
            if (string.IsNullOrWhiteSpace(entryId) || _database == null || !_database.IsAvailable) return false;

            try
            {
                return _database.Execute(
                    "DELETE FROM ClipboardHistory WHERE EntryId = @id;",
                    Database.Param("@id", entryId)) > 0;
            }
            catch (Exception ex)
            {
                Log.Error("Could not delete a clipboard entry.", ex);
                return false;
            }
        }

        internal int DeleteAll()
        {
            if (_database == null || !_database.IsAvailable) return 0;

            try
            {
                return _database.Execute("DELETE FROM ClipboardHistory;");
            }
            catch (Exception ex)
            {
                Log.Error("Could not clear clipboard history.", ex);
                return 0;
            }
        }

        internal int EnforceLimit(int historyLimit)
        {
            if (_database == null || !_database.IsAvailable) return 0;

            int limit = Math.Max(1, Math.Min(MaxHistoryLimit, historyLimit));

            try
            {
                return _database.Execute(
                    @"DELETE FROM ClipboardHistory
                      WHERE IsPinned = 0
                        AND EntryId NOT IN (
                            SELECT EntryId FROM ClipboardHistory
                            WHERE IsPinned = 0
                            ORDER BY CreatedUtc DESC, EntryId DESC
                            LIMIT @limit);",
                    Database.Param("@limit", limit));
            }
            catch (Exception ex)
            {
                Log.Error("Could not enforce the clipboard history limit.", ex);
                return 0;
            }
        }

        private static ClipboardEntry Read(Dictionary<string, object> row)
        {
            return new ClipboardEntry
            {
                Id = row["EntryId"] as string,
                Content = row["Content"] as string ?? string.Empty,
                IsPinned = Convert.ToInt32(row["IsPinned"] ?? 0) != 0,
                CreatedUtc = ModuleUtil.FromIso(row["CreatedUtc"]) ?? DateTime.UtcNow,
            };
        }
    }
}
