using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace RightDock.Services
{
    /// <summary>
    /// Types text with SendInput Unicode events, one key at a time, never by pasting, following
    /// the plan from HumanTyping. A single job can run at a time; Stop/Pause/Resume and an
    /// external Escape hook drive the cancellation.
    /// </summary>
    internal sealed class TypingEngine : IDisposable
    {
        private readonly ManualResetEventSlim _resume = new ManualResetEventSlim(true);
        private CancellationTokenSource _cts;
        private volatile bool _active;
        private volatile bool _paused;
        private volatile string _stopReason = "Typing stopped.";

        internal event Action<TypingProgress> Progress;

        internal bool IsActive => _active;

        internal bool IsPaused => _paused;

        internal bool Start(string text, IntPtr target, TypingOptions options)
        {
            if (_active || string.IsNullOrEmpty(text)) return false;

            if (!ForegroundTracker.IsExternalWindow(target))
            {
                Report(TypingState.Failed, 0, 0,
                    "Click into the app you want to type in, then try again.");
                return false;
            }

            TypingOptions settings = options ?? new TypingOptions();
            _active = true;
            _paused = false;
            _stopReason = "Typing stopped.";
            _resume.Set();

            _cts = new CancellationTokenSource();
            CancellationToken token = _cts.Token;

            try
            {
                NativeMethods.SetForegroundWindow(target);
            }
            catch (Exception ex)
            {
                Log.Error("Could not restore the target window focus.", ex);
            }

            Task.Run(() => Run(text, target, settings, token));
            return true;
        }

        internal void Stop(string reason)
        {
            if (!_active) return;

            _stopReason = string.IsNullOrWhiteSpace(reason) ? "Typing stopped." : reason;
            _paused = false;
            _resume.Set();

            try
            {
                _cts?.Cancel();
            }
            catch (Exception ex)
            {
                Log.Error("Could not cancel typing.", ex);
            }
        }

        internal void Pause()
        {
            if (!_active || _paused) return;
            _paused = true;
            _resume.Reset();
        }

        internal void Resume()
        {
            if (!_active || !_paused) return;
            _paused = false;
            _resume.Set();
        }

        public void Dispose()
        {
            Stop("Right Dock is closing.");
        }

        private void Run(string text, IntPtr target, TypingOptions options, CancellationToken token)
        {
            int total = text.Length;
            int sent = 0;

            try
            {
                // Give the target window a moment to receive focus after the panel closes.
                if (token.WaitHandle.WaitOne(160) || !ValidateTarget(target))
                {
                    Report(TypingState.Stopped, sent, total, "The window you were typing in is closed.");
                    return;
                }

                if (!IsSameProcessForeground(target))
                {
                    try
                    {
                        NativeMethods.SetForegroundWindow(target);
                        token.WaitHandle.WaitOne(160);
                    }
                    catch
                    {
                        // Fall through to the focus check below.
                    }
                }

                if (!IsSameProcessForeground(target))
                {
                    Fail(sent, total, "Click into the app you want to type in, then try again.");
                    return;
                }

                int seconds = TypingTiming.ClampDelaySeconds(options.StartDelaySeconds);
                for (int remaining = seconds; remaining > 0; remaining--)
                {
                    Report(TypingState.Countdown, 0, total,
                        "Typing starts in " + remaining + (remaining == 1 ? " second…" : " seconds…"));

                    if (token.WaitHandle.WaitOne(1000))
                    {
                        Finish(sent, total);
                        return;
                    }
                }

                if (IsModifierDown()) Report(TypingState.Countdown, 0, total, "Let go of the keys to start typing");
                if (!WaitForModifiers(token))
                {
                    Finish(sent, total);
                    return;
                }

                List<Keystroke> plan = HumanTyping.Plan(text, options, new Random());
                int leftMs = HumanTyping.TotalMs(plan);
                Report(TypingState.Typing, 0, total, "Typing…", leftMs);

                // Keys are due at fixed moments on this clock, so late timer ticks do not add up.
                var clock = Stopwatch.StartNew();
                long due = 0;
                long lastReport = 0;

                foreach (Keystroke stroke in plan)
                {
                    if (token.IsCancellationRequested)
                    {
                        Finish(sent, total);
                        return;
                    }

                    if (_paused)
                    {
                        Report(TypingState.Paused, sent, total, "Paused.", leftMs);
                        Log.Info("Typing paused at " + sent + "/" + total + " characters.");
                        try
                        {
                            _resume.Wait(token);
                        }
                        catch (OperationCanceledException)
                        {
                            Finish(sent, total);
                            return;
                        }

                        Log.Info("Typing resumed at " + sent + "/" + total + " characters.");
                        Report(TypingState.Typing, sent, total, "Typing…", leftMs);
                        due = clock.ElapsedMilliseconds;
                    }

                    if (IsModifierDown())
                    {
                        if (!WaitForModifiers(token))
                        {
                            Finish(sent, total);
                            return;
                        }

                        due = clock.ElapsedMilliseconds;
                    }

                    // Check before every key so simulated keys can never land in RightDock or
                    // in an unrelated window after a focus change.
                    if (!IsSameProcessForeground(target))
                    {
                        Log.Info("Typing lost the target window; foreground is now '"
                            + (ForegroundTracker.ProcessName(NativeMethods.GetForegroundWindow())
                               ?? "unknown") + "'.");
                        Fail(sent, total, "Typing stopped because you switched to another window.");
                        return;
                    }

                    if (!Press(stroke))
                    {
                        Fail(sent, total,
                            "Windows blocked the typing. That app may be running as administrator.");
                        return;
                    }

                    sent = stroke.Done;
                    leftMs = Math.Max(0, leftMs - stroke.DelayMs);

                    long now = clock.ElapsedMilliseconds;
                    if (now - lastReport >= 90)
                    {
                        lastReport = now;
                        Report(TypingState.Typing, sent, total, "Typing…", leftMs);
                    }

                    due += stroke.DelayMs;
                    int wait = (int)Math.Max(0, due - clock.ElapsedMilliseconds);
                    if (wait > 0 && token.WaitHandle.WaitOne(wait))
                    {
                        Finish(sent, total);
                        return;
                    }
                }

                Report(TypingState.Completed, sent, total, "Typing complete.");
            }
            catch (Exception ex)
            {
                Log.Error("Typing failed.", ex);
                Report(TypingState.Failed, sent, total, "Typing failed. See the log for details.");
            }
            finally
            {
                _active = false;
                _paused = false;
                _resume.Set();

                try
                {
                    _cts?.Dispose();
                }
                catch
                {
                    // Disposing the token source is best-effort.
                }

                _cts = null;
            }
        }

        private void Finish(int sent, int total)
        {
            Report(TypingState.Stopped, sent, total, _stopReason);
        }

        private void Fail(int sent, int total, string message)
        {
            Report(TypingState.Failed, sent, total, message);
        }

        /// <summary>
        /// A typed letter, Enter or Backspace would become a shortcut while one of these is held,
        /// so typing waits until it is let go. False when typing was stopped meanwhile.
        /// </summary>
        private static bool WaitForModifiers(CancellationToken token)
        {
            while (IsModifierDown())
            {
                if (token.WaitHandle.WaitOne(25)) return false;
            }

            return true;
        }

        private static bool IsModifierDown()
        {
            return NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) < 0
                || NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) < 0
                || NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) < 0
                || NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN) < 0
                || NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN) < 0;
        }

        private static bool ValidateTarget(IntPtr target)
        {
            return target != IntPtr.Zero
                && NativeMethods.IsWindow(target)
                && NativeMethods.IsWindowVisible(target)
                && ForegroundTracker.IsExternalWindow(target);
        }

        private static bool IsSameProcessForeground(IntPtr target)
        {
            IntPtr foreground = NativeMethods.GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            if (foreground == target) return true;

            try
            {
                NativeMethods.GetWindowThreadProcessId(target, out uint targetPid);
                NativeMethods.GetWindowThreadProcessId(foreground, out uint foregroundPid);
                return targetPid != 0 && targetPid == foregroundPid;
            }
            catch
            {
                return false;
            }
        }

        private static bool Press(Keystroke stroke)
        {
            switch (stroke.Action)
            {
                case KeyAction.Character: return SendUnicode(stroke.Character);
                case KeyAction.Enter: return SendVirtualKey((ushort)NativeMethods.VK_RETURN);
                case KeyAction.Tab: return SendVirtualKey((ushort)NativeMethods.VK_TAB);
                case KeyAction.Backspace: return SendVirtualKey((ushort)NativeMethods.VK_BACK);
                default: return true;
            }
        }

        private static bool SendUnicode(char c)
        {
            var inputs = new NativeMethods.INPUT[2];
            inputs[0].type = NativeMethods.INPUT_KEYBOARD;
            inputs[0].union.ki = new NativeMethods.KEYBDINPUT
            {
                wVk = 0,
                wScan = c,
                dwFlags = NativeMethods.KEYEVENTF_UNICODE,
            };
            inputs[1].type = NativeMethods.INPUT_KEYBOARD;
            inputs[1].union.ki = new NativeMethods.KEYBDINPUT
            {
                wVk = 0,
                wScan = c,
                dwFlags = NativeMethods.KEYEVENTF_UNICODE | NativeMethods.KEYEVENTF_KEYUP,
            };

            return NativeMethods.SendInput(2, inputs,
                Marshal.SizeOf(typeof(NativeMethods.INPUT))) == 2;
        }

        private static bool SendVirtualKey(ushort vk)
        {
            var inputs = new NativeMethods.INPUT[2];
            inputs[0].type = NativeMethods.INPUT_KEYBOARD;
            inputs[0].union.ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = 0,
            };
            inputs[1].type = NativeMethods.INPUT_KEYBOARD;
            inputs[1].union.ki = new NativeMethods.KEYBDINPUT
            {
                wVk = vk,
                wScan = 0,
                dwFlags = NativeMethods.KEYEVENTF_KEYUP,
            };

            return NativeMethods.SendInput(2, inputs,
                Marshal.SizeOf(typeof(NativeMethods.INPUT))) == 2;
        }

        private void Report(TypingState state, int sent, int total, string message, int remainingMs = 0)
        {
            if (state == TypingState.Completed || state == TypingState.Stopped
                || state == TypingState.Failed)
            {
                _active = false;
                Log.Info("Typing " + state + ": " + message + " (" + sent + "/" + total + " characters).");
            }

            var progress = new TypingProgress
            {
                State = state,
                Sent = sent,
                Total = total,
                Message = message ?? string.Empty,
                RemainingMs = remainingMs,
            };

            try
            {
                Dispatcher dispatcher = Application.Current?.Dispatcher;
                if (dispatcher != null && !dispatcher.CheckAccess())
                {
                    dispatcher.BeginInvoke(new Action(() => Progress?.Invoke(progress)));
                }
                else
                {
                    Progress?.Invoke(progress);
                }
            }
            catch (Exception ex)
            {
                Log.Error("Could not report typing progress.", ex);
            }
        }
    }
}
