using System;
using System.Collections.Generic;
using System.Linq;

namespace RightDock.Services
{
    /// <summary>
    /// Decides from key presses and releases whether a shortcut was used. One made of modifiers
    /// only, such as Ctrl + Win, is also the start of many Windows shortcuts (Ctrl + Win + Left
    /// changes the desktop), so it counts when it is let go and no other key joined in. A shortcut
    /// with a letter counts as soon as the letter goes down.
    /// </summary>
    internal sealed class ChordDetector
    {
        private static readonly uint[] Modifiers =
        {
            (uint)NativeMethods.VK_CONTROL, (uint)NativeMethods.VK_SHIFT,
            (uint)NativeMethods.VK_MENU, (uint)NativeMethods.VK_LWIN,
        };

        private readonly Func<uint, bool> _isDown;
        private readonly HashSet<uint> _keys = new HashSet<uint>();
        private readonly HashSet<uint> _down = new HashSet<uint>();
        private bool _onRelease;
        private bool _spoiled;

        /// <param name="isDown">Asks the keyboard itself: a key let go on the lock screen is never reported.</param>
        internal ChordDetector(Func<uint, bool> isDown)
        {
            _isDown = isDown;
        }

        /// <summary>True while a modifier-only shortcut is held and nothing else was pressed.</summary>
        internal bool IsHeld { get; private set; }

        internal void SetKeys(IEnumerable<uint> keys)
        {
            _keys.Clear();
            if (keys != null) _keys.UnionWith(keys);
            _onRelease = _keys.All(key => Modifiers.Contains(key));
            IsHeld = false;
            _spoiled = _down.Count > 0;
        }

        internal void Reset()
        {
            _down.Clear();
            _spoiled = false;
            IsHeld = false;
        }

        /// <summary>True when this press completes the shortcut.</summary>
        internal bool KeyDown(uint key)
        {
            _down.RemoveWhere(other => other != key && !_isDown(other));
            ForgetWhenReleased();
            if (!_down.Add(key) || _keys.Count == 0) return false;

            if (!_keys.Contains(key))
            {
                _spoiled = true;
                IsHeld = false;
                return false;
            }

            if (!_down.SetEquals(_keys)) return false;
            if (!_onRelease) return true;

            IsHeld = !_spoiled;
            return false;
        }

        /// <summary>True when this release completes the shortcut.</summary>
        internal bool KeyUp(uint key)
        {
            _down.Remove(key);
            bool used = IsHeld && _keys.Contains(key);
            if (used) IsHeld = false;
            ForgetWhenReleased();
            return used;
        }

        private void ForgetWhenReleased()
        {
            if (_down.Overlaps(_keys)) return;
            _spoiled = false;
            IsHeld = false;
        }
    }
}
