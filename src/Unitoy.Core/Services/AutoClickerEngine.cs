using Unitoy.Core.Models;
using Unitoy.Core.Native;

namespace Unitoy.Core.Services;

public sealed class AutoClickerEngine : IDisposable
{
    private CancellationTokenSource? _cts;
    private Task? _worker;
    private CancellationTokenSource? _recordCts;
    private Task? _recordWorker;
    private readonly Random _rng = new();

    public bool IsRunning { get; private set; }
    public bool IsRecording { get; private set; }
    public bool IsPlayingMacro { get; private set; }
    public long TotalClicks { get; private set; }

    public event Action<bool>? RunningStateChanged;
    public event Action<bool>? RecordingStateChanged;
    public event Action<bool>? MacroPlaybackStateChanged;
    public event Action<AutoClickerMacroStep>? MacroStepRecorded;
    public event Action<long>? ClickCountChanged;

    public static int ComputeIntervalMs(AutoClickerSettings cfg)
    {
        long total = (long)Math.Max(0, cfg.Hours) * 3_600_000L
                   + (long)Math.Max(0, cfg.Minutes) * 60_000L
                   + (long)Math.Max(0, cfg.Seconds) * 1_000L
                   + Math.Max(0, cfg.Milliseconds);
        return (int)Math.Clamp(total, 1, int.MaxValue);
    }

    public void Start(AutoClickerSettings settings, Action<ClickMouseButton, ClickType, ClickPositionMode, int, int>? clickAction = null)
    {
        if (IsRunning) return;

        var executor = clickAction ?? PerformNativeClick;
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        IsRunning = true;
        TotalClicks = 0;
        RunningStateChanged?.Invoke(true);
        ClickCountChanged?.Invoke(0);

        int baseDelayMs = ComputeIntervalMs(settings);
        int maxClicks = settings.RepeatMode == ClickRepeatMode.FixedCount
            ? Math.Max(1, settings.RepeatCount)
            : int.MaxValue;

        _worker = Task.Run(async () =>
        {
            try
            {
                for (int i = 0; i < maxClicks && !token.IsCancellationRequested; i++)
                {
                    executor(
                        settings.MouseButton,
                        settings.ClickType,
                        settings.PositionMode,
                        settings.FixedX,
                        settings.FixedY);

                    TotalClicks++;
                    ClickCountChanged?.Invoke(TotalClicks);

                    if (i + 1 >= maxClicks) break;

                    int delay = baseDelayMs;
                    if (settings.EnableRandomOffset && settings.RandomOffsetMs > 0)
                    {
                        int jitter = _rng.Next(-settings.RandomOffsetMs, settings.RandomOffsetMs + 1);
                        delay = Math.Max(1, baseDelayMs + jitter);
                    }

                    await Task.Delay(delay, token);
                }
            }
            catch (OperationCanceledException)
            {
                // Normal stop
            }
            finally
            {
                IsRunning = false;
                RunningStateChanged?.Invoke(false);
            }
        }, token);
    }

    public void Stop()
    {
        if (!IsRunning) return;
        try
        {
            _cts?.Cancel();
        }
        catch
        {
            // Ignore
        }
    }

    public void Toggle(AutoClickerSettings settings)
    {
        if (IsRunning) Stop();
        else Start(settings);
    }

    public void StartRecording(List<AutoClickerMacroStep> targetList)
    {
        if (IsRecording || IsRunning) return;
        IsRecording = true;
        RecordingStateChanged?.Invoke(true);

        _recordCts?.Dispose();
        _recordCts = new CancellationTokenSource();
        var token = _recordCts.Token;
        long startTick = Environment.TickCount64;
        long lastEventTick = startTick;

        bool prevL = Win32Interop.IsKeyDown(Win32Interop.VK_LBUTTON);
        bool prevR = Win32Interop.IsKeyDown(Win32Interop.VK_RBUTTON);
        bool prevM = Win32Interop.IsKeyDown(0x04); // VK_MBUTTON
        Win32Interop.GetCursorPos(out var lastPt);

        _recordWorker = Task.Run(async () =>
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE))
                    {
                        break;
                    }

                    bool curL = Win32Interop.IsKeyDown(Win32Interop.VK_LBUTTON);
                    bool curR = Win32Interop.IsKeyDown(Win32Interop.VK_RBUTTON);
                    bool curM = Win32Interop.IsKeyDown(0x04);

                    long now = Environment.TickCount64;
                    if (now - startTick > 350 && Win32Interop.GetNormalizedCursorPos(out int px, out int py, out double nx, out double ny))
                    {
                        ClickMouseButton? pressed = null;
                        if (curL && !prevL) pressed = ClickMouseButton.Left;
                        else if (curR && !prevR) pressed = ClickMouseButton.Right;
                        else if (curM && !prevM) pressed = ClickMouseButton.Middle;

                        if (pressed.HasValue)
                        {
                            int delay = (int)Math.Clamp(now - lastEventTick, 10, 30_000);
                            lastEventTick = now;
                            lastPt = new Win32Interop.POINT { X = px, Y = py };

                            var step = new AutoClickerMacroStep
                            {
                                X = px,
                                Y = py,
                                NormX = nx,
                                NormY = ny,
                                Button = pressed.Value,
                                DelayMs = delay,
                                IsMoveOnly = false
                            };
                            lock (targetList)
                            {
                                targetList.Add(step);
                            }
                            MacroStepRecorded?.Invoke(step);
                        }
                        else if (now - lastEventTick >= 35 &&
                                 (Math.Abs(px - lastPt.X) >= 6 || Math.Abs(py - lastPt.Y) >= 6))
                        {
                            int delay = (int)Math.Clamp(now - lastEventTick, 15, 30_000);
                            lastEventTick = now;
                            lastPt = new Win32Interop.POINT { X = px, Y = py };

                            var moveStep = new AutoClickerMacroStep
                            {
                                X = px,
                                Y = py,
                                NormX = nx,
                                NormY = ny,
                                Button = ClickMouseButton.Left,
                                DelayMs = delay,
                                IsMoveOnly = true
                            };
                            lock (targetList)
                            {
                                targetList.Add(moveStep);
                            }
                        }
                    }

                    prevL = curL;
                    prevR = curR;
                    prevM = curM;
                    await Task.Delay(15, token);
                }
            }
            catch (OperationCanceledException)
            {
                // Normal stop
            }
            finally
            {
                IsRecording = false;
                RecordingStateChanged?.Invoke(false);
            }
        }, token);
    }

    public void StopRecording()
    {
        if (!IsRecording) return;
        try { _recordCts?.Cancel(); } catch { }
    }

    public void ToggleRecording(List<AutoClickerMacroStep> targetList)
    {
        if (IsRecording) StopRecording();
        else StartRecording(targetList);
    }

    public void StartMacroPlayback(
        AutoClickerSettings settings,
        Action<ClickMouseButton, int, int>? clickAction = null,
        Action<int, int>? moveAction = null,
        int initialDelayMs = 250)
    {
        List<AutoClickerMacroStep> steps;
        lock (settings.RecordedSteps)
        {
            if (IsRunning || IsRecording || settings.RecordedSteps.Count == 0) return;
            steps = settings.RecordedSteps.ToList();
        }

        var doClick = clickAction ?? ((btn, x, y) =>
        {
            Win32Interop.SetCursorPos(x, y);
            Win32Interop.SendMouseClick(btn);
        });

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        IsRunning = true;
        IsPlayingMacro = true;
        TotalClicks = 0;
        RunningStateChanged?.Invoke(true);
        MacroPlaybackStateChanged?.Invoke(true);
        ClickCountChanged?.Invoke(0);

        int loops = settings.MacroRepeatUntilStopped ? int.MaxValue : Math.Max(1, settings.MacroRepeatCount);

        _worker = Task.Run(async () =>
        {
            try
            {
                if (initialDelayMs > 0)
                {
                    await Task.Delay(initialDelayMs, token);
                }

                for (int loop = 0; loop < loops && !token.IsCancellationRequested; loop++)
                {
                    foreach (var step in steps)
                    {
                        if (token.IsCancellationRequested || Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE))
                            return;

                        await Task.Delay(Math.Max(1, step.DelayMs), token);

                        if (token.IsCancellationRequested || Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE))
                            return;

                        if (step.IsMoveOnly)
                        {
                            if (moveAction is not null)
                                moveAction(step.X, step.Y);
                            else if (step.NormX >= 0 && step.NormY >= 0)
                                Win32Interop.MoveMouseNormalized(step.NormX, step.NormY);
                            else
                                Win32Interop.SetCursorPos(step.X, step.Y);
                        }
                        else
                        {
                            if (clickAction is not null)
                                clickAction(step.Button, step.X, step.Y);
                            else if (step.NormX >= 0 && step.NormY >= 0)
                                Win32Interop.ClickMouseNormalized(step.NormX, step.NormY, step.Button);
                            else
                                doClick(step.Button, step.X, step.Y);
                            TotalClicks++;
                            ClickCountChanged?.Invoke(TotalClicks);
                        }
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // Normal stop
            }
            finally
            {
                IsRunning = false;
                IsPlayingMacro = false;
                RunningStateChanged?.Invoke(false);
                MacroPlaybackStateChanged?.Invoke(false);
            }
        }, token);
    }

    public void ToggleMacroPlayback(AutoClickerSettings settings)
    {
        if (IsPlayingMacro) Stop();
        else StartMacroPlayback(settings);
    }

    private static void PerformNativeClick(
        ClickMouseButton button,
        ClickType clickType,
        ClickPositionMode positionMode,
        int fixedX,
        int fixedY)
    {
        if (positionMode == ClickPositionMode.FixedLocation)
        {
            Win32Interop.SetCursorPos(fixedX, fixedY);
        }

        Win32Interop.SendMouseClick(button);
        if (clickType == ClickType.Double)
        {
            Thread.Sleep(25);
            Win32Interop.SendMouseClick(button);
        }
    }

    public void Dispose()
    {
        Stop();
        StopRecording();
        _cts?.Dispose();
        _recordCts?.Dispose();
    }
}
