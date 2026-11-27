using System;
using System.Collections.Generic;
using RightDock.Modules;

namespace RightDock.Data
{
    internal sealed class PromptItem
    {
        internal string Id { get; set; }

        internal string Title { get; set; }

        internal string Body { get; set; } = string.Empty;

        internal DateTime CreatedUtc { get; set; }

        internal DateTime UpdatedUtc { get; set; }

        internal string DisplayTitle =>
            string.IsNullOrWhiteSpace(Title) ? "Untitled prompt" : Title.Trim();
    }

    internal sealed class PromptStore
    {
        private readonly Database _database;

        internal PromptStore(Database database)
        {
            _database = database;
        }

        internal List<PromptItem> Query()
        {
            var items = new List<PromptItem>();
            if (_database == null || !_database.IsAvailable) return items;

            try
            {
                foreach (Dictionary<string, object> row in _database.Query(
                    @"SELECT PromptId, Title, Body, CreatedUtc, UpdatedUtc
                      FROM Prompts ORDER BY UpdatedUtc DESC LIMIT 500"))
                {
                    items.Add(Read(row));
                }
            }
            catch (Exception ex)
            {
                Services.Log.Error("Could not query prompts.", ex);
            }

            return items;
        }

        internal PromptItem Get(string promptId)
        {
            if (string.IsNullOrWhiteSpace(promptId) || _database == null || !_database.IsAvailable) return null;

            try
            {
                List<Dictionary<string, object>> rows = _database.Query(
                    @"SELECT PromptId, Title, Body, CreatedUtc, UpdatedUtc
                      FROM Prompts WHERE PromptId = @id",
                    Database.Param("@id", promptId));
                return rows.Count == 0 ? null : Read(rows[0]);
            }
            catch (Exception ex)
            {
                Services.Log.Error("Could not load a prompt.", ex);
                return null;
            }
        }

        internal string Add(PromptItem prompt)
        {
            if (prompt == null || _database == null || !_database.IsAvailable) return null;

            string id = ModuleUtil.NewId();
            DateTime now = DateTime.UtcNow;

            try
            {
                _database.Execute(
                    @"INSERT INTO Prompts (PromptId, Title, Body, CreatedUtc, UpdatedUtc)
                      VALUES (@id, @title, @body, @now, @now);",
                    Database.Param("@id", id),
                    Database.Param("@title", string.IsNullOrWhiteSpace(prompt.Title) ? null : prompt.Title.Trim()),
                    Database.Param("@body", prompt.Body ?? string.Empty),
                    Database.Param("@now", ModuleUtil.Iso(now)));

                return id;
            }
            catch (Exception ex)
            {
                Services.Log.Error("Could not add a prompt.", ex);
                return null;
            }
        }

        internal bool Update(PromptItem prompt)
        {
            if (prompt == null || string.IsNullOrWhiteSpace(prompt.Id)
                || _database == null || !_database.IsAvailable)
            {
                return false;
            }

            try
            {
                return _database.Execute(
                    @"UPDATE Prompts SET Title = @title, Body = @body, UpdatedUtc = @now
                      WHERE PromptId = @id;",
                    Database.Param("@title", string.IsNullOrWhiteSpace(prompt.Title) ? null : prompt.Title.Trim()),
                    Database.Param("@body", prompt.Body ?? string.Empty),
                    Database.Param("@now", ModuleUtil.Iso(DateTime.UtcNow)),
                    Database.Param("@id", prompt.Id)) > 0;
            }
            catch (Exception ex)
            {
                Services.Log.Error("Could not update a prompt.", ex);
                return false;
            }
        }

        internal bool Delete(string promptId)
        {
            if (string.IsNullOrWhiteSpace(promptId) || _database == null || !_database.IsAvailable) return false;

            try
            {
                return _database.Execute(
                    "DELETE FROM Prompts WHERE PromptId = @id;",
                    Database.Param("@id", promptId)) > 0;
            }
            catch (Exception ex)
            {
                Services.Log.Error("Could not delete a prompt.", ex);
                return false;
            }
        }

        private static PromptItem Read(Dictionary<string, object> row)
        {
            return new PromptItem
            {
                Id = row["PromptId"] as string,
                Title = row["Title"] as string,
                Body = row["Body"] as string ?? string.Empty,
                CreatedUtc = ModuleUtil.FromIso(row["CreatedUtc"]) ?? DateTime.UtcNow,
                UpdatedUtc = ModuleUtil.FromIso(row["UpdatedUtc"]) ?? DateTime.UtcNow,
            };
        }
    }
}