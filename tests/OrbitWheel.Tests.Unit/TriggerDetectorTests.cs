using OrbitWheel.Core;

namespace OrbitWheel.Tests.Unit;

public class TriggerDetectorTests
{
    private const uint LShift = 0xA0;
    private const uint RShift = 0xA1;
    private const uint LCtrl = 0xA2;
    private const uint KeyA = 0x41;

    private static TriggerDetector New(TriggerMode mode = TriggerMode.Tap) => new() { Key = TriggerKey.Shift, Mode = mode };

    private static void StartDrag(TriggerDetector d)
    {
        d.LeftButtonDown(100, 100);
        d.MouseMove(120, 100, 4, 4);
        Assert.True(d.IsDragging);
    }

    [Fact]
    public void Tap_during_drag_opens_the_wheel()
    {
        var d = New();
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyDown(LShift, 1000, false));
        Assert.Equal(TriggerSignal.Trigger, d.KeyUp(LShift, 1100, false));
    }

    [Fact]
    public void Shift_pressed_before_the_drag_never_opens_the_wheel()
    {
        // Shift-drag to move a file in File Explorer: Shift goes down, then the drag starts.
        var d = New();
        d.KeyDown(LShift, 1000, false);
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1150, false));
        Assert.Equal(TriggerSignal.DragEnded, d.LeftButtonUp());
    }

    [Fact]
    public void Shift_pressed_between_click_and_drag_start_does_not_count()
    {
        var d = New();
        d.LeftButtonDown(100, 100);
        d.KeyDown(LShift, 1000, false);
        d.MouseMove(130, 100, 4, 4);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1100, false));
    }

    [Fact]
    public void Ctrl_drag_and_ctrl_shift_drag_do_not_open_the_wheel()
    {
        var d = New();
        d.KeyDown(LCtrl, 1000, false);
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LCtrl, 1100, false));

        d.LeftButtonUp();
        d.KeyDown(LCtrl, 2000, false);
        d.KeyDown(LShift, 2010, false);
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 2100, false));
        Assert.Equal(TriggerSignal.None, d.KeyUp(LCtrl, 2110, false));
    }

    [Fact]
    public void Other_keys_during_a_drag_do_nothing()
    {
        var d = New();
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyDown(LCtrl, 1000, false));
        Assert.Equal(TriggerSignal.None, d.KeyUp(LCtrl, 1050, false));
        Assert.Equal(TriggerSignal.None, d.KeyDown(KeyA, 1100, false));
        Assert.Equal(TriggerSignal.None, d.KeyUp(KeyA, 1150, false));
    }

    [Fact]
    public void Shift_without_a_drag_does_nothing()
    {
        var d = New();
        d.KeyDown(LShift, 1000, false);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1050, false));

        // A click without moving past the drag threshold is not a drag.
        d.LeftButtonDown(100, 100);
        d.MouseMove(102, 101, 4, 4);
        d.KeyDown(LShift, 2000, false);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 2050, false));
        Assert.Equal(TriggerSignal.None, d.LeftButtonUp());
    }

    [Fact]
    public void Holding_shift_too_long_or_typing_with_it_is_not_a_tap()
    {
        var d = New();
        StartDrag(d);
        d.KeyDown(LShift, 1000, false);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1400, false));

        d.KeyDown(LShift, 2000, false);
        d.KeyDown(KeyA, 2050, false);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 2100, false));
    }

    [Fact]
    public void Auto_repeat_does_not_restart_the_tap_timer()
    {
        var d = New();
        StartDrag(d);
        d.KeyDown(LShift, 1000, false);
        d.KeyDown(LShift, 1250, false);
        d.KeyDown(LShift, 1280, false);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1350, false));
    }

    [Fact]
    public void Repeated_taps_cycle_and_either_shift_works()
    {
        var d = New();
        StartDrag(d);
        d.KeyDown(LShift, 1000, false);
        Assert.Equal(TriggerSignal.Trigger, d.KeyUp(LShift, 1080, false));
        d.KeyDown(RShift, 1500, false);
        Assert.Equal(TriggerSignal.Trigger, d.KeyUp(RShift, 1580, false));
    }

    [Fact]
    public void Shift_held_across_drags_does_not_fire_in_the_next_drag()
    {
        var d = New();
        StartDrag(d);
        d.KeyDown(LShift, 1000, false);
        d.LeftButtonUp();
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1100, false));
    }

    [Fact]
    public void Injected_keys_are_ignored_and_pause_blocks_the_trigger()
    {
        var d = New();
        StartDrag(d);
        d.KeyDown(LShift, 1000, true);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1050, true));

        d.Paused = true;
        d.KeyDown(LShift, 2000, false);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 2050, false));
    }

    [Fact]
    public void Hold_mode_fires_once_on_press_during_drag_but_not_for_a_key_held_before()
    {
        var d = New(TriggerMode.Hold);
        d.KeyDown(LShift, 1000, false);
        StartDrag(d);
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 1500, false));

        Assert.Equal(TriggerSignal.Trigger, d.KeyDown(LShift, 2000, false));
        Assert.Equal(TriggerSignal.None, d.KeyUp(LShift, 2500, false));
        Assert.Equal(TriggerSignal.None, d.KeyDown(LShift, 3000, false));
    }

    [Fact]
    public void Tap_timer_survives_the_tick_count_wrapping()
    {
        var d = New();
        StartDrag(d);
        d.KeyDown(LShift, uint.MaxValue - 50, false);
        Assert.Equal(TriggerSignal.Trigger, d.KeyUp(LShift, 49, false));
    }
}
