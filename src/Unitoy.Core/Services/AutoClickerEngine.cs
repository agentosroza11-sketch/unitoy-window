using Unitoy.Core.Models;
using Unitoy.Core.Native;

namespace Unitoy.Core.Services;

public sealed class AutoClickerEngine : IDisposable
{
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private Task? _worker;
    private long _runGeneration;
    private CancellationTokenSource? _recordCts;
    private Task? _recordWorker;
    private long _recordGeneration;
    private long _totalClicks;

    public bool IsRunning { get; private set; }
    public bool IsRecording { get; private set; }
    public bool IsPlayingMacro { get; private set; }
    public long TotalClicks => Interlocked.Read(ref _totalClicks);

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
        CancellationTokenSource cts;
        long generation;
        lock (_gate)
        {
            if (IsRunning || IsRecording) return;
            cts = new CancellationTokenSource();
            _cts = cts;
            generation = ++_runGeneration;
            IsRunning = true;
            IsPlayingMacro = false;
            Interlocked.Exchange(ref _totalClicks, 0);
        }

        var token = cts.Token;
        RunningStateChanged?.Invoke(true);
        ClickCountChanged?.Invoke(0);

        int baseDelayMs = ComputeIntervalMs(settings);
        int maxClicks = settings.RepeatMode == ClickRepeatMode.FixedCount
            ? Math.Max(1, settings.RepeatCount)
            : int.MaxValue;
        bool enableRandomOffset = settings.EnableRandomOffset;
        int randomOffsetMs = Math.Clamp(settings.RandomOffsetMs, 0, int.MaxValue - 1);
        var mouseButton = settings.MouseButton;
        var clickType = settings.ClickType;
        var positionMode = settings.PositionMode;
        int fixedX = settings.FixedX;
        int fixedY = settings.FixedY;

        _worker = Task.Run(async () =>
        {
            try
            {
                for (int i = 0; i < maxClicks && !token.IsCancellationRequested; i++)
                {
                    if (clickAction is not null)
                    {
                        clickAction(mouseButton, clickType, positionMode, fixedX, fixedY);
                    }
                    else
                    {
                        await PerformNativeClickAsync(mouseButton, clickType, positionMode, fixedX, fixedY, token);
                    }

                    long count = Interlocked.Increment(ref _totalClicks);
                    ClickCountChanged?.Invoke(count);

                    if (i + 1 >= maxClicks) break;

                    int delay = baseDelayMs;
                    if (enableRandomOffset && randomOffsetMs > 0)
                    {
                        int jitter = Random.Shared.Next(-randomOffsetMs, randomOffsetMs + 1);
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
                bool cleared = false;
                lock (_gate)
                {
                    if (_runGeneration == generation)
                    {
                        IsRunning = false;
                        if (ReferenceEquals(_cts, cts)) _cts = null;
                        cleared = true;
                    }
                }
                cts.Dispose();
                if (cleared) RunningStateChanged?.Invoke(false);
            }
        });
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (!IsRunning) return;
            cts = _cts;
        }
        try
        {
            cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already finished
        }
    }

    public void Toggle(AutoClickerSettings settings)
    {
        if (IsRunning) Stop();
        else Start(settings);
    }

    public void StartRecording(List<AutoClickerMacroStep> targetList)
    {
        CancellationTokenSource cts;
        long generation;
        lock (_gate)
        {
            if (IsRecording || IsRunning) return;
            cts = new CancellationTokenSource();
            _recordCts = cts;
            generation = ++_recordGeneration;
            IsRecording = true;
        }

        RecordingStateChanged?.Invoke(true);

        var token = cts.Token;
        long startTick = Environment.TickCount64;
        long lastEventTick = 0;

        bool prevL = Win32Interop.IsKeyDown(Win32Interop.VK_LBUTTON);
        bool prevR = Win32Interop.IsKeyDown(Win32Interop.VK_RBUTTON);
        bool prevM = Win32Interop.IsKeyDown(0x04); // VK_MBUTTON
        int lastPx = 0, lastPy = 0;
        Win32Interop.GetNormalizedCursorPos(out lastPx, out lastPy, out _, out _);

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
                            int delay = lastEventTick == 0 ? 50 : (int)Math.Clamp(now - lastEventTick, 10, 30_000);
                            lastEventTick = now;
                            lastPx = px;
                            lastPy = py;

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
                        else if ((lastEventTick == 0 || now - lastEventTick >= 35) &&
                                 (Math.Abs(px - lastPx) >= 6 || Math.Abs(py - lastPy) >= 6))
                        {
                            int delay = lastEventTick == 0 ? 35 : (int)Math.Clamp(now - lastEventTick, 15, 30_000);
                            lastEventTick = now;
                            lastPx = px;
                            lastPy = py;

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
                bool cleared = false;
                lock (_gate)
                {
                    if (_recordGeneration == generation)
                    {
                        IsRecording = false;
                        if (ReferenceEquals(_recordCts, cts)) _recordCts = null;
                        cleared = true;
                    }
                }
                cts.Dispose();
                if (cleared) RecordingStateChanged?.Invoke(false);
            }
        });
    }

    public void StopRecording()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (!IsRecording) return;
            cts = _recordCts;
        }
        try { cts?.Cancel(); } catch (ObjectDisposedException) { }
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
        CancellationTokenSource cts;
        long generation;

        lock (_gate)
        {
            if (IsRunning || IsRecording) return;
            lock (settings.RecordedSteps)
            {
                if (settings.RecordedSteps.Count == 0) return;
                steps = settings.RecordedSteps.ToList();
            }

            cts = new CancellationTokenSource();
            _cts = cts;
            generation = ++_runGeneration;
            IsRunning = true;
            IsPlayingMacro = true;
            Interlocked.Exchange(ref _totalClicks, 0);
        }

        var doClick = clickAction ?? ((btn, x, y) =>
        {
            Win32Interop.SetCursorPos(x, y);
            Win32Interop.SendMouseClick(btn);
        });

        var token = cts.Token;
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
                    await DelayWithEscapeCheckAsync(initialDelayMs, token);
                }

                for (int loop = 0; loop < loops && !token.IsCancellationRequested; loop++)
                {
                    foreach (var step in steps)
                    {
                        if (token.IsCancellationRequested || Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE))
                            return;

                        if (!await DelayWithEscapeCheckAsync(Math.Max(1, step.DelayMs), token))
                            return;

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
                            long count = Interlocked.Increment(ref _totalClicks);
                            ClickCountChanged?.Invoke(count);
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
                bool cleared = false;
                lock (_gate)
                {
                    if (_runGeneration == generation)
                    {
                        IsRunning = false;
                        IsPlayingMacro = false;
                        if (ReferenceEquals(_cts, cts)) _cts = null;
                        cleared = true;
                    }
                }
                cts.Dispose();
                if (cleared)
                {
                    RunningStateChanged?.Invoke(false);
                    MacroPlaybackStateChanged?.Invoke(false);
                }
            }
        });
    }

    public void ToggleMacroPlayback(AutoClickerSettings settings)
    {
        if (IsPlayingMacro) Stop();
        else StartMacroPlayback(settings);
    }

    private static async Task<bool> DelayWithEscapeCheckAsync(int delayMs, CancellationToken token)
    {
        int remaining = delayMs;
        while (remaining > 0)
        {
            if (token.IsCancellationRequested || Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE))
                return false;
            int slice = Math.Min(remaining, 50);
            await Task.Delay(slice, token);
            remaining -= slice;
        }
        return !Win32Interop.IsKeyDown(Win32Interop.VK_ESCAPE);
    }

    private static async Task PerformNativeClickAsync(
        ClickMouseButton button,
        ClickType clickType,
        ClickPositionMode positionMode,
        int fixedX,
        int fixedY,
        CancellationToken token)
    {
        if (positionMode == ClickPositionMode.FixedLocation)
        {
            Win32Interop.SetCursorPos(fixedX, fixedY);
        }

        Win32Interop.SendMouseClick(button);
        if (clickType == ClickType.Double)
        {
            await Task.Delay(25, token);
            Win32Interop.SendMouseClick(button);
        }
    }

    public void Dispose()
    {
        Stop();
        StopRecording();
    }
}
