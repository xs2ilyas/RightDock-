using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using RightDock.Data;
using RightDock.Services;

namespace RightDock.Modules
{
    internal sealed class ModuleEntry
    {
        internal ModuleEntry(IProductivityModule module, ModuleState state)
        {
            Module = module;
            State = state;
        }

        internal IProductivityModule Module { get; }

        internal ModuleState State { get; }

        internal bool Initialized { get; set; }

        internal bool Active { get; set; }
    }

    internal sealed class ModuleManager : IDisposable
    {
        private readonly List<ModuleEntry> _entries = new List<ModuleEntry>();
        private readonly Dictionary<string, ModuleState> _savedStates;
        private readonly ModuleStateStore _store;
        private readonly ModuleContext _context;
        private readonly PopupHost _popups;

        private bool _started;
        private bool _disposed;

        internal ModuleManager(Database database, Scheduler scheduler, NotificationService notifications,
            SoundService sounds, AppSettings settings)
        {
            _store = new ModuleStateStore(database);
            _savedStates = _store.LoadAll();
            _context = new ModuleContext(settings, database, scheduler, notifications, sounds);
            _context.OpenExpanded = moduleId =>
            {
                ModuleEntry entry = Find(moduleId);
                if (entry != null) OpenExpanded(entry);
            };
            _context.ToggleCompact = moduleId =>
            {
                ModuleEntry entry = Find(moduleId);
                if (entry != null) ToggleCompact(entry, null);
            };
            _context.ClosePopup = moduleId => _popups.Close(moduleId);
            _context.RefreshModule = moduleId =>
            {
                ModuleEntry entry = Find(moduleId);
                if (entry != null && entry.Initialized)
                {
                    try
                    {
                        entry.Module.Activate();
                    }
                    catch (Exception ex)
                    {
                        Log.Error("Module refresh failed: " + moduleId, ex);
                    }
                }
            };
            _context.FindModule = FindActive;
            _context.LoadModuleConfig = moduleId =>
            {
                ModuleEntry entry = Find(moduleId);
                return entry?.State.ConfigJson;
            };
            _context.SaveModuleConfig = (moduleId, json) =>
            {
                ModuleEntry entry = Find(moduleId);
                if (entry == null) return;

                entry.State.ConfigJson = string.IsNullOrWhiteSpace(json) ? "{}" : json;
                _store.Save(entry.State);
            };
            _popups = new PopupHost();
            _popups.ExpandRequested = module =>
            {
                ModuleEntry entry = Find(module?.Id);
                if (entry != null) OpenExpanded(entry);
            };
            _popups.IconResolver = module =>
            {
                string custom = Find(module?.Id)?.State.IconKey;
                return string.IsNullOrWhiteSpace(custom) ? module?.IconKey : custom;
            };
            _popups.OpenCountChanged += count =>
            {
                PopupCountChanged?.Invoke(count);
                PanelsChanged?.Invoke();
            };
        }

        internal event Action DockItemsChanged;

        internal event Action<int> PopupCountChanged;

        /// <summary>Raised when any module panel (popup or custom window) opens or closes.</summary>
        internal event Action PanelsChanged;

        internal IReadOnlyList<ModuleEntry> Entries => _entries;

        internal ModuleContext Context => _context;

        internal void Register(IProductivityModule module)
        {
            if (_disposed || module == null || string.IsNullOrWhiteSpace(module.Id)) return;

            bool duplicate = _entries.Any(entry =>
                string.Equals(entry.Module.Id, module.Id, StringComparison.OrdinalIgnoreCase));
            if (duplicate) return;

            if (!_savedStates.TryGetValue(module.Id, out ModuleState state))
            {
                state = new ModuleState
                {
                    ModuleId = module.Id,
                    IsEnabled = true,
                    IsVisible = module.ShowInDockByDefault,
                    SortOrder = _entries.Count,
                };
            }

            _entries.Add(new ModuleEntry(module, state));
            if (module is ICustomSurfaceModule surface)
            {
                surface.SurfaceChanged += () => PanelsChanged?.Invoke();
            }

            Log.Info("Registered module: " + module.Id);
        }

        internal void Start()
        {
            if (_started || _disposed) return;
            _started = true;

            foreach (ModuleEntry entry in OrderedEntries())
            {
                if (entry.State.IsEnabled) EnsureInitialized(entry);
            }

            DockItemsChanged?.Invoke();
        }

        internal List<ModuleEntry> GetDockEntries()
        {
            return _entries
                .Where(entry => entry.State.IsEnabled && entry.State.IsVisible)
                .OrderBy(entry => entry.State.SortOrder)
                .ToList();
        }

        internal List<ModuleEntry> OrderedEntries()
        {
            return _entries.OrderBy(entry => entry.State.SortOrder).ToList();
        }

        internal ModuleEntry Find(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId)) return null;

            return _entries.FirstOrDefault(entry =>
                string.Equals(entry.Module.Id, moduleId, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>A module that is switched on and started, or null.</summary>
        internal IProductivityModule FindActive(string moduleId)
        {
            ModuleEntry entry = Find(moduleId);
            if (_disposed || entry == null || !entry.State.IsEnabled) return null;
            EnsureInitialized(entry);
            return entry.Active ? entry.Module : null;
        }

        internal bool IsPanelOpen(ModuleEntry entry)
        {
            if (entry == null) return false;
            if (_popups.IsOpen(entry.Module.Id)) return true;
            return entry.Module is ICustomSurfaceModule surface && surface.IsSurfaceOpen;
        }

        internal void SetEnabled(string moduleId, bool enabled)
        {
            ModuleEntry entry = Find(moduleId);
            if (entry == null || entry.State.IsEnabled == enabled) return;

            entry.State.IsEnabled = enabled;
            _store.Save(entry.State);

            if (enabled)
            {
                EnsureInitialized(entry);
            }
            else
            {
                _popups.Close(moduleId);
                (entry.Module as ICustomSurfaceModule)?.CloseSurface();
                Deactivate(entry);
            }

            DockItemsChanged?.Invoke();
        }

        internal void SetVisible(string moduleId, bool visible)
        {
            ModuleEntry entry = Find(moduleId);
            if (entry == null || entry.State.IsVisible == visible) return;

            entry.State.IsVisible = visible;
            _store.Save(entry.State);
            DockItemsChanged?.Invoke();
        }

        /// <summary>Moves a module to another place among the ones shown in the dock.</summary>
        internal void MoveInDock(string moduleId, int index)
        {
            List<ModuleEntry> shown = GetDockEntries();
            int from = shown.FindIndex(entry => string.Equals(entry.Module.Id, moduleId, StringComparison.OrdinalIgnoreCase));
            if (from < 0 || index < 0 || index >= shown.Count || index == from) return;
            DragReorder.Move(shown, from, index);

            // Hidden and switched-off modules keep their places in between.
            List<ModuleEntry> all = OrderedEntries();
            int next = 0;
            for (int i = 0; i < all.Count; i++)
            {
                ModuleEntry entry = all[i].State.IsEnabled && all[i].State.IsVisible ? shown[next++] : all[i];
                if (entry.State.SortOrder == i) continue;
                entry.State.SortOrder = i;
                _store.Save(entry.State);
            }

            DockItemsChanged?.Invoke();
        }

        internal void SetAppearance(string moduleId, string iconKey, string iconColor, int iconSize)
        {
            ModuleEntry entry = Find(moduleId);
            if (entry == null) return;

            string key = string.IsNullOrWhiteSpace(iconKey) ? null : iconKey.Trim();
            string color = string.IsNullOrWhiteSpace(iconColor) ? null : iconColor.Trim();
            int size = AppSettings.NormalizeIconSize(iconSize) == iconSize ? iconSize : 0;

            if (entry.State.IconKey == key && entry.State.IconColor == color && entry.State.IconSize == size)
            {
                return;
            }

            entry.State.IconKey = key;
            entry.State.IconColor = color;
            entry.State.IconSize = size;
            _store.Save(entry.State);
            DockItemsChanged?.Invoke();
        }

        internal void ToggleCompact(string moduleId)
        {
            ModuleEntry entry = Find(moduleId);
            if (entry != null) ToggleCompact(entry, null);
        }

        internal void ToggleCompact(ModuleEntry entry, FrameworkElement anchor)
        {
            if (entry == null || !entry.State.IsEnabled) return;

            if (_popups.IsOpen(entry.Module.Id))
            {
                _popups.Close(entry.Module.Id);
                return;
            }

            EnsureInitialized(entry);

            if (entry.Module is ICustomSurfaceModule surface)
            {
                try
                {
                    surface.ToggleSurface(anchor);
                }
                catch (Exception ex)
                {
                    Log.Error("Could not open the window for " + entry.Module.Id + ".", ex);
                }

                return;
            }

            try
            {
                FrameworkElement view = entry.Module.CreateCompactView();
                if (view == null) return;
                _popups.ShowCompact(entry.Module, view, anchor);
            }
            catch (Exception ex)
            {
                Log.Error("Could not open the compact view for " + entry.Module.Id + ".", ex);
            }
        }

        internal void OpenExpanded(ModuleEntry entry)
        {
            if (entry == null || !entry.State.IsEnabled) return;

            EnsureInitialized(entry);

            try
            {
                FrameworkElement view = entry.Module.CreateExpandedView();
                if (view == null) return;
                _popups.ShowExpanded(entry.Module, view);
            }
            catch (Exception ex)
            {
                Log.Error("Could not open the expanded view for " + entry.Module.Id + ".", ex);
            }
        }

        internal void ClosePopups()
        {
            _popups.CloseAll();
        }

        internal void CloseAllPanels()
        {
            _popups.CloseAll();
            foreach (ModuleEntry entry in _entries)
            {
                if (entry.Initialized) (entry.Module as ICustomSurfaceModule)?.CloseSurface();
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            _popups.CloseAll();

            foreach (ModuleEntry entry in _entries)
            {
                Deactivate(entry);
            }

            _popups.Dispose();
        }

        private void EnsureInitialized(ModuleEntry entry)
        {
            if (!entry.Initialized)
            {
                try
                {
                    entry.Module.Initialize(_context);
                    entry.Initialized = true;
                }
                catch (Exception ex)
                {
                    Log.Error("Module initialization failed: " + entry.Module.Id, ex);
                    return;
                }
            }

            if (!entry.Active)
            {
                try
                {
                    entry.Module.Activate();
                    entry.Active = true;
                }
                catch (Exception ex)
                {
                    Log.Error("Module activation failed: " + entry.Module.Id, ex);
                }
            }
        }

        private void Deactivate(ModuleEntry entry)
        {
            if (!entry.Active) return;

            try
            {
                entry.Module.Deactivate();
            }
            catch (Exception ex)
            {
                Log.Error("Module deactivation failed: " + entry.Module.Id, ex);
            }

            entry.Active = false;
        }
    }
}
