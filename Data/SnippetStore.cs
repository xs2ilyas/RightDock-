using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;
using RightDock.Modules;
using RightDock.Services;

namespace RightDock.Data
{
    internal sealed class SnippetCategory
    {
        internal string Id { get; set; }

        internal string Name { get; set; } = string.Empty;
    }

    internal sealed class SnippetTag
    {
        internal string Id { get; set; }

        internal string Name { get; set; } = string.Empty;

        internal int Usage { get; set; }
    }

    internal sealed class SnippetItem
    {
        internal string Id { get; set; }

        internal string Title { get; set; } = string.Empty;

        internal string Content { get; set; } = string.Empty;

        internal string CategoryId { get; set; }

        internal string CategoryName { get; set; }

        internal bool IsPinned { get; set; }

        internal DateTime CreatedUtc { get; set; }

        internal DateTime UpdatedUtc { get; set; }

        internal List<string> Tags { get; set; } = new List<string>();
    }

    internal sealed class SnippetStore
    {
        private static readonly string[] DefaultCategories =
        {
            "General", "Professional Replies", "Email Templates",
            "Social Media", "Frequently Used", "Personal",
        };

        private readonly Database _database;

        internal SnippetStore(Database database)
        {
            _database = database;
        }

        internal void EnsureSeeded()
        {
            if (_database == null || !_database.IsAvailable) return;

            try
            {
                object count = _database.Scalar("SELECT COUNT(*) FROM SnippetCategories;");
                if (count != null && Convert.ToInt32(count) > 0) return;

                DateTime now = DateTime.UtcNow;
                var statements = new List<(string, SqliteParameter[])>();
                foreach (string name in DefaultCategories)
                {
                    statements.Add((
                        @"INSERT INTO SnippetCategories (CategoryId, Name, CreatedUtc, UpdatedUtc)
                          VALUES (@id, @name, @now, @now);",
                        new[]
                        {
                            Database.Param("@id", ModuleUtil.NewId()),
                            Database.Param("@name", name),
                            Database.Param("@now", ModuleUtil.Iso(now)),
                        }));
                }

                _database.ExecuteTransaction(statements);
            }
            catch (Exception ex)
            {
                Log.Error("Could not seed snippet categories.", ex);
            }
        }

        internal List<SnippetCategory> Categories()
        {
            var items = new List<SnippetCategory>();
            if (_database == null || !_database.IsAvailable) return items;

            try
            {
                foreach (Dictionary<string, object> row in _database.Query(
                    "SELECT CategoryId, Name FROM SnippetCategories ORDER BY Name COLLATE NOCASE;"))
                {
                    items.Add(new SnippetCategory
                    {
                        Id = row["CategoryId"] as string,
                        Name = row["Name"] as string ?? string.Empty,
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not query snippet categories.", ex);
            }

            return items;
        }

        internal string AddCategory(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0 || _database == null || !_database.IsAvailable) return null;

            string id = ModuleUtil.NewId();
            DateTime now = DateTime.UtcNow;

            try
            {
                _database.Execute(
                    @"INSERT INTO SnippetCategories (CategoryId, Name, CreatedUtc, UpdatedUtc)
                      VALUES (@id, @name, @now, @now);",
                    Database.Param("@id", id),
                    Database.Param("@name", trimmed),
                    Database.Param("@now", ModuleUtil.Iso(now)));
                return id;
            }
            catch (Exception)
            {
                // The unique index rejects duplicate names; no need to log user input.
                return null;
            }
        }

        internal bool RenameCategory(string categoryId, string name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(categoryId) || trimmed.Length == 0
                || _database == null || !_database.IsAvailable)
            {
                return false;
            }

            try
            {
                return _database.Execute(
                    @"UPDATE SnippetCategories SET Name = @name, UpdatedUtc = @now
                      WHERE CategoryId = @id;",
                    Database.Param("@name", trimmed),
                    Database.Param("@now", ModuleUtil.Iso(DateTime.UtcNow)),
                    Database.Param("@id", categoryId)) > 0;
            }
            catch (Exception)
            {
                return false;
            }
        }

        internal bool DeleteCategory(string categoryId)
        {
            if (string.IsNullOrWhiteSpace(categoryId) || _database == null || !_database.IsAvailable) return false;

            try
            {
                // Snippets keep their content; the foreign key sets CategoryId to NULL.
                return _database.Execute(
                    "DELETE FROM SnippetCategories WHERE CategoryId = @id;",
                    Database.Param("@id", categoryId)) > 0;
            }
            catch (Exception ex)
            {
                Log.Error("Could not delete a snippet category.", ex);
                return false;
            }
        }

        internal List<SnippetTag> Tags()
        {
            var items = new List<SnippetTag>();
            if (_database == null || !_database.IsAvailable) return items;

            try
            {
                foreach (Dictionary<string, object> row in _database.Query(
                    @"SELECT t.TagId, t.Name, COUNT(a.SnippetId) AS Usage
                      FROM SnippetTags t
                      LEFT JOIN SnippetTagAssignments a ON a.TagId = t.TagId
                      GROUP BY t.TagId, t.Name
                      ORDER BY t.Name COLLATE NOCASE;"))
                {
                    items.Add(new SnippetTag
                    {
                        Id = row["TagId"] as string,
                        Name = row["Name"] as string ?? string.Empty,
                        Usage = row["Usage"] == null ? 0 : Convert.ToInt32(row["Usage"]),
                    });
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not query snippet tags.", ex);
            }

            return items;
        }

        internal List<SnippetItem> Query(string search, string categoryId, string tagId)
        {
            var items = new List<SnippetItem>();
            if (_database == null || !_database.IsAvailable) return items;

            string trimmed = (search ?? string.Empty).Trim();
            string pattern = "%" + ModuleUtil.EscapeLike(trimmed) + "%";

            try
            {
                List<Dictionary<string, object>> rows = _database.Query(
                    @"SELECT s.SnippetId, s.Title, s.Content, s.CategoryId,
                             c.Name AS CategoryName, s.IsPinned, s.CreatedUtc, s.UpdatedUtc
                      FROM Snippets s
                      LEFT JOIN SnippetCategories c ON c.CategoryId = s.CategoryId
                      WHERE (@search = '' OR s.Title LIKE @pattern ESCAPE '\'
                             OR s.Content LIKE @pattern ESCAPE '\')
                        AND (@category IS NULL OR s.CategoryId = @category)
                        AND (@tag IS NULL OR EXISTS (
                                SELECT 1 FROM SnippetTagAssignments a
                                WHERE a.SnippetId = s.SnippetId AND a.TagId = @tag))
                      ORDER BY s.IsPinned DESC, s.UpdatedUtc DESC
                      LIMIT 500;",
                    Database.Param("@search", trimmed),
                    Database.Param("@pattern", pattern),
                    Database.Param("@category", string.IsNullOrWhiteSpace(categoryId) ? null : categoryId),
                    Database.Param("@tag", string.IsNullOrWhiteSpace(tagId) ? null : tagId));

                foreach (Dictionary<string, object> row in rows)
                {
                    items.Add(Read(row));
                }

                AttachTags(items);
            }
            catch (Exception ex)
            {
                Log.Error("Could not query snippets.", ex);
            }

            return items;
        }

        internal SnippetItem Get(string snippetId)
        {
            if (string.IsNullOrWhiteSpace(snippetId) || _database == null || !_database.IsAvailable) return null;

            try
            {
                List<Dictionary<string, object>> rows = _database.Query(
                    @"SELECT s.SnippetId, s.Title, s.Content, s.CategoryId,
                             c.Name AS CategoryName, s.IsPinned, s.CreatedUtc, s.UpdatedUtc
                      FROM Snippets s
                      LEFT JOIN SnippetCategories c ON c.CategoryId = s.CategoryId
                      WHERE s.SnippetId = @id;",
                    Database.Param("@id", snippetId));

                if (rows.Count == 0) return null;

                var item = Read(rows[0]);
                AttachTags(new List<SnippetItem> { item });
                return item;
            }
            catch (Exception ex)
            {
                Log.Error("Could not load a snippet.", ex);
                return null;
            }
        }

        internal string Save(SnippetItem item)
        {
            if (item == null || string.IsNullOrWhiteSpace(item.Content)
                || _database == null || !_database.IsAvailable)
            {
                return null;
            }

            string title = string.IsNullOrWhiteSpace(item.Title)
                ? DeriveTitle(item.Content)
                : item.Title.Trim();

            string categoryId = ResolveCategory(item.CategoryId);
            List<string> tagIds = ResolveTags(item.Tags);
            DateTime now = DateTime.UtcNow;
            bool insert = string.IsNullOrWhiteSpace(item.Id);
            string id = insert ? ModuleUtil.NewId() : item.Id;

            var statements = new List<(string, SqliteParameter[])>();

            if (insert)
            {
                statements.Add((
                    @"INSERT INTO Snippets
                          (SnippetId, Title, Content, CategoryId, IsPinned, CreatedUtc, UpdatedUtc)
                      VALUES (@id, @title, @content, @category, @pinned, @now, @now);",
                    new[]
                    {
                        Database.Param("@id", id),
                        Database.Param("@title", title),
                        Database.Param("@content", item.Content),
                        Database.Param("@category", categoryId),
                        Database.Param("@pinned", item.IsPinned ? 1 : 0),
                        Database.Param("@now", ModuleUtil.Iso(now)),
                    }));
            }
            else
            {
                statements.Add((
                    @"UPDATE Snippets
                      SET Title = @title, Content = @content, CategoryId = @category,
                          IsPinned = @pinned, UpdatedUtc = @now
                      WHERE SnippetId = @id;",
                    new[]
                    {
                        Database.Param("@title", title),
                        Database.Param("@content", item.Content),
                        Database.Param("@category", categoryId),
                        Database.Param("@pinned", item.IsPinned ? 1 : 0),
                        Database.Param("@now", ModuleUtil.Iso(now)),
                        Database.Param("@id", id),
                    }));

                statements.Add((
                    "DELETE FROM SnippetTagAssignments WHERE SnippetId = @id;",
                    new[] { Database.Param("@id", id) }));
            }

            foreach (string tagId in tagIds)
            {
                statements.Add((
                    @"INSERT OR IGNORE INTO SnippetTagAssignments (SnippetId, TagId)
                      VALUES (@snippet, @tag);",
                    new[]
                    {
                        Database.Param("@snippet", id),
                        Database.Param("@tag", tagId),
                    }));
            }

            return _database.ExecuteTransaction(statements) ? id : null;
        }

        internal bool Delete(string snippetId)
        {
            if (string.IsNullOrWhiteSpace(snippetId) || _database == null || !_database.IsAvailable) return false;

            try
            {
                return _database.Execute(
                    "DELETE FROM Snippets WHERE SnippetId = @id;",
                    Database.Param("@id", snippetId)) > 0;
            }
            catch (Exception ex)
            {
                Log.Error("Could not delete a snippet.", ex);
                return false;
            }
        }

        internal string Duplicate(string snippetId)
        {
            SnippetItem source = Get(snippetId);
            if (source == null) return null;

            var copy = new SnippetItem
            {
                Title = source.Title + " copy",
                Content = source.Content,
                CategoryId = source.CategoryId,
                IsPinned = false,
                Tags = new List<string>(source.Tags),
            };

            return Save(copy);
        }

        internal bool SetPinned(string snippetId, bool pinned)
        {
            if (string.IsNullOrWhiteSpace(snippetId) || _database == null || !_database.IsAvailable) return false;

            try
            {
                return _database.Execute(
                    @"UPDATE Snippets SET IsPinned = @pinned, UpdatedUtc = @now
                      WHERE SnippetId = @id;",
                    Database.Param("@pinned", pinned ? 1 : 0),
                    Database.Param("@now", ModuleUtil.Iso(DateTime.UtcNow)),
                    Database.Param("@id", snippetId)) > 0;
            }
            catch (Exception ex)
            {
                Log.Error("Could not change a snippet pin.", ex);
                return false;
            }
        }

        internal string FindOrCreateTag(string name)
        {
            string trimmed = (name ?? string.Empty).Trim();
            if (trimmed.Length == 0 || _database == null || !_database.IsAvailable) return null;

            try
            {
                List<Dictionary<string, object>> rows = _database.Query(
                    "SELECT TagId FROM SnippetTags WHERE Name = @name COLLATE NOCASE;",
                    Database.Param("@name", trimmed));

                if (rows.Count > 0) return rows[0]["TagId"] as string;

                string id = ModuleUtil.NewId();
                _database.Execute(
                    @"INSERT INTO SnippetTags (TagId, Name, CreatedUtc)
                      VALUES (@id, @name, @now);",
                    Database.Param("@id", id),
                    Database.Param("@name", trimmed),
                    Database.Param("@now", ModuleUtil.Iso(DateTime.UtcNow)));
                return id;
            }
            catch (Exception ex)
            {
                Log.Error("Could not resolve a snippet tag.", ex);
                return null;
            }
        }

        private List<string> ResolveTags(IEnumerable<string> names)
        {
            var ids = new List<string>();
            if (names == null) return ids;

            foreach (string name in names.Where(n => !string.IsNullOrWhiteSpace(n)))
            {
                string id = FindOrCreateTag(name);
                if (id != null && !ids.Contains(id)) ids.Add(id);
            }

            return ids;
        }

        private string ResolveCategory(string categoryId)
        {
            if (string.IsNullOrWhiteSpace(categoryId)) return null;

            try
            {
                object found = _database.Scalar(
                    "SELECT CategoryId FROM SnippetCategories WHERE CategoryId = @id;",
                    Database.Param("@id", categoryId));
                return found == null ? null : categoryId;
            }
            catch
            {
                return null;
            }
        }

        private void AttachTags(List<SnippetItem> items)
        {
            if (items.Count == 0) return;

            var byId = items.ToDictionary(item => item.Id, StringComparer.Ordinal);
            foreach (Dictionary<string, object> row in _database.Query(
                @"SELECT a.SnippetId, t.Name
                  FROM SnippetTagAssignments a
                  JOIN SnippetTags t ON t.TagId = a.TagId
                  ORDER BY t.Name COLLATE NOCASE;"))
            {
                string snippetId = row["SnippetId"] as string;
                if (snippetId != null && byId.TryGetValue(snippetId, out SnippetItem item))
                {
                    item.Tags.Add(row["Name"] as string ?? string.Empty);
                }
            }
        }

        private static SnippetItem Read(Dictionary<string, object> row)
        {
            return new SnippetItem
            {
                Id = row["SnippetId"] as string,
                Title = row["Title"] as string ?? string.Empty,
                Content = row["Content"] as string ?? string.Empty,
                CategoryId = row["CategoryId"] as string,
                CategoryName = row["CategoryName"] as string,
                IsPinned = Convert.ToInt32(row["IsPinned"] ?? 0) != 0,
                CreatedUtc = ModuleUtil.FromIso(row["CreatedUtc"]) ?? DateTime.UtcNow,
                UpdatedUtc = ModuleUtil.FromIso(row["UpdatedUtc"]) ?? DateTime.UtcNow,
            };
        }

        private static string DeriveTitle(string content)
        {
            string first = (content ?? string.Empty)
                .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault() ?? "Untitled snippet";
            first = first.Trim();
            if (first.Length == 0) return "Untitled snippet";
            return first.Length <= 60 ? first : first.Substring(0, 57).TrimEnd() + "…";
        }
    }
}
