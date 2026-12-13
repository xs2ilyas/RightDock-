using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Text;
using System.Windows.Media;
using System.Windows.Threading;

namespace RightDock.Services
{
    /// <summary>
    /// Plays ringtones. A "ring" is one play of the tone; the focus timer rings three times.
    /// Generated tones and Windows sounds play through SoundPlayer; custom files (mp3, wma,
    /// m4a, wav) play through MediaPlayer. Each ring is capped so long files stay short.
    /// </summary>
    internal sealed class SoundService : IDisposable
    {
        internal const int TimerRings = 3;

        private const double MaxRingSeconds = 6.0;
        private const double MinRingSeconds = 0.8;
        private const double RingGapSeconds = 0.4;

        private readonly AppSettings _settings;
        private readonly Dictionary<string, SoundPlayer> _players =
            new Dictionary<string, SoundPlayer>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, double> _durations =
            new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private readonly List<MemoryStream> _streams = new List<MemoryStream>();

        private DispatcherTimer _ringTimer;
        private SoundPlayer _activePlayer;
        private MediaPlayer _media;
        private string _mediaPath;
        private string _ringKey;
        private int _ringsLeft;
        private bool _disposed;

        internal SoundService(AppSettings settings)
        {
            _settings = settings;
        }

        /// <summary>Raised when ringing starts or stops.</summary>
        internal event Action RingingChanged;

        /// <summary>Generated bell tones, used by the reminder sound picker.</summary>
        internal static IReadOnlyList<SoundOption> Options => BellSynth.Catalog;

        internal bool IsRinging => _ringTimer != null;

        /// <summary>Focus session finished: the chosen ringtone rings three times.</summary>
        internal void PlayFocusComplete()
        {
            Ring(FocusKey, TimerRings, "focus session complete");
        }

        /// <summary>Break finished: the chosen ringtone rings three times.</summary>
        internal void PlayBreakComplete()
        {
            Ring(FocusKey, TimerRings, "break complete");
        }

        internal void PlayReminder()
        {
            if (_settings == null || !_settings.NotificationsEnabled) return;
            Ring(ReminderKey, 1, "reminder");
        }

        internal void PreviewRingtone(string key)
        {
            Ring(Ringtones.IsValid(key) ? key : Ringtones.DefaultFocus, 1, "ringtone preview");
        }

        internal void PreviewFocus(string key)
        {
            Ring(Ringtones.IsValid(key) ? key : Ringtones.DefaultFocus, TimerRings, "focus preview");
        }

        internal void PreviewReminder(string key)
        {
            Ring(BellSynth.IsKnown(key) ? key : BellSynth.DefaultReminder, 1, "reminder preview");
        }

        internal void StopRinging()
        {
            if (_ringTimer == null) return;
            CancelRings();
        }

        private string FocusKey
        {
            get
            {
                string key = _settings?.FocusSound;
                return Ringtones.IsValid(key) ? key : Ringtones.DefaultFocus;
            }
        }

        private string ReminderKey
        {
            get
            {
                string key = _settings?.ReminderSound;
                return BellSynth.IsKnown(key) ? key : BellSynth.DefaultReminder;
            }
        }

        private void Ring(string key, int rings, string label)
        {
            if (_disposed || string.IsNullOrWhiteSpace(key)) return;

            CancelRings();
            if (key == Ringtones.Silent) return;

            _ringKey = key;
            _ringsLeft = Math.Max(1, rings);
            Log.Info("Ringtone: " + label + " using \"" + Ringtones.DisplayName(key) + "\" x" + _ringsLeft + ".");

            double seconds = Ringtones.IsFile(key) ? MaxRingSeconds : DurationOf(key);
            _ringTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromSeconds(Clamp(seconds) + RingGapSeconds),
            };
            _ringTimer.Tick += OnRingTick;

            if (!RingOnce())
            {
                CancelRings();
                return;
            }

            _ringTimer.Start();
            RingingChanged?.Invoke();
        }

        private void OnRingTick(object sender, EventArgs e)
        {
            if (_ringsLeft <= 0 || !RingOnce())
            {
                CancelRings();
            }
        }

        private bool RingOnce()
        {
            _ringsLeft--;

            try
            {
                if (Ringtones.IsFile(_ringKey))
                {
                    return PlayMedia(Ringtones.FilePath(_ringKey));
                }

                SoundPlayer player = GetPlayer(_ringKey);
                if (player == null) return false;

                _activePlayer = player;
                player.Play();
                return true;
            }
            catch (Exception ex)
            {
                Log.Error("Could not play the ringtone \"" + _ringKey + "\".", ex);
                return false;
            }
        }

        private bool PlayMedia(string path)
        {
            if (!File.Exists(path)) return false;

            if (_media == null || !string.Equals(_mediaPath, path, StringComparison.OrdinalIgnoreCase))
            {
                CloseMedia();
                _media = new MediaPlayer { Volume = 1.0 };
                _media.MediaOpened += OnMediaOpened;
                _media.MediaFailed += OnMediaFailed;
                _media.Open(new Uri(path, UriKind.Absolute));
                _mediaPath = path;
            }
            else
            {
                _media.Stop();
                _media.Position = TimeSpan.Zero;
            }

            _media.Play();
            return true;
        }

        private void OnMediaOpened(object sender, EventArgs e)
        {
            if (_media == null || _ringTimer == null || !_media.NaturalDuration.HasTimeSpan) return;

            double seconds = Clamp(_media.NaturalDuration.TimeSpan.TotalSeconds);
            _ringTimer.Interval = TimeSpan.FromSeconds(seconds + RingGapSeconds);
        }

        private void OnMediaFailed(object sender, ExceptionEventArgs e)
        {
            Log.Error("Could not play the custom ringtone \"" + _mediaPath + "\".", e.ErrorException);
            CancelRings();
        }

        private SoundPlayer GetPlayer(string key)
        {
            if (_players.TryGetValue(key, out SoundPlayer cached)) return cached;

            try
            {
                SoundPlayer player;
                if (Ringtones.IsWindows(key))
                {
                    player = new SoundPlayer(Ringtones.WindowsPath(key));
                }
                else
                {
                    var stream = new MemoryStream(BellSynth.CreateWav(key), false);
                    _streams.Add(stream);
                    player = new SoundPlayer(stream);
                }

                player.Load();
                _players[key] = player;
                return player;
            }
            catch (Exception ex)
            {
                Log.Error("Could not prepare the ringtone \"" + key + "\".", ex);
                return null;
            }
        }

        private double DurationOf(string key)
        {
            if (_durations.TryGetValue(key, out double cached)) return cached;

            double seconds = Ringtones.IsWindows(key)
                ? WavDuration(Ringtones.WindowsPath(key))
                : BellSynth.DurationOf(key);

            _durations[key] = seconds;
            return seconds;
        }

        /// <summary>Reads the length of a PCM wave file from its header.</summary>
        internal static double WavDuration(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                using (var reader = new BinaryReader(stream, Encoding.ASCII))
                {
                    if (new string(reader.ReadChars(4)) != "RIFF") return MaxRingSeconds;
                    reader.ReadInt32();
                    if (new string(reader.ReadChars(4)) != "WAVE") return MaxRingSeconds;

                    int byteRate = 0;
                    while (stream.Position + 8 <= stream.Length)
                    {
                        string id = new string(reader.ReadChars(4));
                        int size = reader.ReadInt32();

                        if (id == "fmt ")
                        {
                            long start = stream.Position;
                            reader.ReadInt16();
                            reader.ReadInt16();
                            reader.ReadInt32();
                            byteRate = reader.ReadInt32();
                            stream.Position = start + size + (size & 1);
                        }
                        else if (id == "data")
                        {
                            return byteRate > 0 ? (double)size / byteRate : MaxRingSeconds;
                        }
                        else
                        {
                            stream.Position += size + (size & 1);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not read the length of \"" + path + "\".", ex);
            }

            return MaxRingSeconds;
        }

        private static double Clamp(double seconds)
        {
            if (double.IsNaN(seconds) || seconds <= 0) return MaxRingSeconds;
            return Math.Max(MinRingSeconds, Math.Min(MaxRingSeconds, seconds));
        }

        private void CancelRings()
        {
            bool wasRinging = _ringTimer != null;

            if (_ringTimer != null)
            {
                _ringTimer.Stop();
                _ringTimer.Tick -= OnRingTick;
                _ringTimer = null;
            }

            try
            {
                _activePlayer?.Stop();
            }
            catch
            {
                // Stopping a finished sound is best-effort.
            }

            _activePlayer = null;

            try
            {
                _media?.Stop();
            }
            catch
            {
                // Stopping a finished sound is best-effort.
            }

            _ringsLeft = 0;
            if (wasRinging) RingingChanged?.Invoke();
        }

        private void CloseMedia()
        {
            if (_media == null) return;

            _media.MediaOpened -= OnMediaOpened;
            _media.MediaFailed -= OnMediaFailed;
            try
            {
                _media.Stop();
                _media.Close();
            }
            catch
            {
                // Best-effort cleanup.
            }

            _media = null;
            _mediaPath = null;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            CancelRings();
            CloseMedia();

            foreach (SoundPlayer player in _players.Values)
            {
                try
                {
                    player.Stop();
                    player.Dispose();
                }
                catch
                {
                    // Shutdown cleanup is best-effort.
                }
            }

            _players.Clear();

            foreach (MemoryStream stream in _streams)
            {
                stream.Dispose();
            }

            _streams.Clear();
        }
    }
}
