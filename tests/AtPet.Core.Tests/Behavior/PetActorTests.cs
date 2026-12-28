using System.Collections.Immutable;
using AtPet.Core.Behavior;
using AtPet.Core.Pets;
using AtPet.Core.Settings;
using AtPet.Core.Tests.Support;
using Microsoft.Extensions.Time.Testing;

namespace AtPet.Core.Tests.Behavior;

public sealed class PetActorTests : IAsyncDisposable
{
    static readonly Display Full = new(new(0, 0, 1920, 1040), 1);

    readonly TestProfile profile = new();
    readonly FakeTimeProvider time = new();
    readonly Displays displays = new(Full);
    readonly SettingsService settings;

    public PetActorTests() => settings = new(profile.Paths, time);

    [Fact]
    public void Music_compresses_at_the_feet_without_walking_or_jumping()
    {
        settings.Update(s => s with { FreeMovement = true, Gravity = true });
        using var actor = Create();
        Run(actor, 2);
        var placed = actor.Frame.Bounds;
        for (int i = 0; i < 700; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(16));
            var beat = new MusicBeat(.4, i * .016);
            var frame = actor.Tick(beat);
            Assert.Equal(placed, frame.Bounds);
            Assert.Equal(beat.Squash, frame.Squash);
            Assert.True(frame.OnBeat);
            Assert.Equal(1 + .42 * beat.Squash, frame.ScaleX);
            Assert.Equal(1 - beat.Squash, frame.ScaleY);
            Assert.Equal(TimeSpan.FromMilliseconds(16), frame.Next);
        }
        var stopped = actor.Tick();
        Assert.False(stopped.OnBeat);
        Assert.Equal((1d, 1d), (stopped.ScaleX, stopped.ScaleY));
        actor.ToggleSleep();
        Assert.Equal(0, actor.Tick(new(.5, 0)).Squash);
        actor.ToggleSleep();
        actor.BeginPress(Center(actor));
        Assert.Equal(0, actor.Tick(new(.5, 0)).Squash);
    }

    public async ValueTask DisposeAsync()
    {
        await settings.DisposeAsync();
        profile.Dispose();
    }

    [Fact]
    public void Disabling_window_docking_releases_the_pet_until_another_drag_after_reenabling()
    {
        settings.Update(s => s with { Gravity = false, FreeMovement = false });
        displays.Host = new(400, 400, 600, 400);
        using var actor = Create();
        DragTo(actor, new(700, 330));
        Assert.Equal(400, actor.Frame.Bounds.Bottom);
        settings.Update(s => s with { WindowDocking = false });
        displays.Host = new(500, 450, 600, 400);
        Assert.Equal(400, actor.Tick().Bounds.Bottom);
        DragTo(actor, new(445, 572));
        Assert.Equal(445, Center(actor).X);
        settings.Update(s => s with { WindowDocking = true });
        Assert.Equal(445, Center(actor).X);
        DragTo(actor, new(455, 572));
        Assert.Equal(450, Center(actor).X);
    }

    [Fact]
    public void Dock_follows_top_through_resize_and_releases_on_close()
    {
        settings.Update(s => s with { Gravity = true, FreeMovement = true });
        displays.Host = new(400, 400, 600, 400);
        using var actor = Create();
        DragTo(actor, new(700, 330));
        Assert.Equal(400, actor.Frame.Bounds.Bottom);
        displays.Host = new(500, 450, 800, 300);
        Run(actor, 10);
        Assert.Equal((900, 450), (Center(actor).X, actor.Frame.Bounds.Bottom));
        displays.Host = null;
        Run(actor, .2);
        Assert.True(actor.Frame.Bounds.Bottom > 450);
    }

    [Theory]
    [InlineData(345, 350, 450)]
    [InlineData(1055, 1050, 1350)]
    public void Dock_uses_sprite_sides_and_can_be_dragged_free(int drop, int snapped, int moved)
    {
        settings.Update(s => s with { Gravity = false });
        displays.Host = new(400, 400, 600, 400);
        using var actor = Create();
        DragTo(actor, new(drop, 572));
        Assert.Equal(snapped, Center(actor).X);
        displays.Host = new(500, 400, 800, 200);
        actor.Tick();
        Assert.Equal((moved, 550), (Center(actor).X, actor.Frame.Bounds.Bottom));
        DragTo(actor, new(800, 700));
        displays.Host = new(300, 300, 400, 300);
        actor.Tick();
        Assert.Equal(new PixelPoint(800, 700), Center(actor));
    }

    [Fact]
    public void Recall_and_cancel_do_not_leave_a_pet_attached()
    {
        displays.Host = new(400, 400, 600, 400);
        using var actor = Create();
        actor.BeginPress(Center(actor));
        actor.DragTo(new(700, 330));
        actor.EndPress(cancelled: true);
        Assert.Equal(408, actor.Frame.Bounds.Bottom);
        DragTo(actor, new(710, 330));
        Assert.Equal(400, actor.Frame.Bounds.Bottom);
        actor.Recall();
        Assert.True(actor.Frame.Bounds.Bottom > 900);
    }

    [Fact]
    public void Dock_rescales_on_another_monitor_and_detaches_if_there_is_no_room()
    {
        displays.Others = [new(new(-1920, 0, 1920, 1040), 1.5)];
        displays.Host = new(400, 400, 600, 400);
        using var actor = Create();
        DragTo(actor, new(700, 330));
        displays.Host = new(-1200, 500, 600, 400);
        var placed = actor.Tick().Bounds;
        Assert.Equal((-900, 500, 234), (Center(actor).X, placed.Bottom, placed.Height));
        displays.Host = new(-1200, 0, 600, 400);
        Assert.Equal(placed, actor.Tick().Bounds);
        displays.Host = new(-1200, 600, 600, 400);
        Assert.Equal(placed, actor.Tick().Bounds);
    }

    [Fact]
    public void A_covered_edge_is_not_a_drop_target()
    {
        displays.Foreground = new(200, 200, 1000, 700);
        displays.Host = new(400, 400, 600, 400);
        using var actor = Create();
        DragTo(actor, new(700, 330));
        Assert.Equal(408, actor.Frame.Bounds.Bottom);
    }

    // ---- Animation

    [Fact]
    public void Frames_follow_the_clock()
    {
        var actor = Create();
        Assert.Equal(("idle", 0, 0), (actor.Frame.Clip.Name, actor.Frame.ClipFrame, actor.Frame.SheetIndex));
        List<int> indices = [];
        for (int i = 0; i < 5; i++)
        {
            time.Advance(TimeSpan.FromMilliseconds(125));
            indices.Add(actor.Tick().SheetIndex);
        }
        Assert.Equal([1, 2, 3, 0, 1], indices);
    }

    [Theory]
    [InlineData(8, 125)]
    [InlineData(1, 125)]
    [InlineData(20, 50)]
    [InlineData(30, 34)]
    public void The_next_tick_is_due_with_the_next_frame(int fps, int milliseconds)
    {
        settings.Update(current => current with { ClipFps = current.ClipFps.Add("cat/idle", fps) });
        Assert.Equal(TimeSpan.FromMilliseconds(milliseconds), Create().Tick().Next);
    }

    [Fact]
    public void One_frame_per_second_is_not_slowed_down_by_the_time_limit()
    {
        settings.Update(current => current with { ClipFps = current.ClipFps.Add("cat/idle", 1) });
        var actor = Create();
        Run(actor, .99);
        Assert.Equal(0, actor.Frame.ClipFrame);
        Run(actor, .02);
        Assert.Equal(1, actor.Frame.ClipFrame);
    }

    [Fact]
    public void A_new_clip_starts_at_its_first_frame_after_a_long_pause()
    {
        settings.Update(current => current with { ClipFps = current.ClipFps.Add("cat/interact", 30) });
        var actor = Create();
        time.Advance(TimeSpan.FromMilliseconds(260));
        actor.Preview("interact");
        Assert.Equal(("interact", 0), (actor.Frame.Clip.Name, actor.Frame.ClipFrame));
    }

    [Fact]
    public void Long_gaps_advance_at_most_a_quarter_second()
    {
        var actor = Create();
        time.Advance(TimeSpan.FromSeconds(7));
        Assert.Equal(2, actor.Tick().ClipFrame);
    }

    // ---- Size and place

    [Fact]
    public void Size_consists_of_the_scaled_cell_and_the_speech_strip()
    {
        var frame = Create(new(160, 192), scale: 1.25).Frame;
        Assert.Equal((200, 56 + 240, 56), (frame.Bounds.Width, frame.Bounds.Height, frame.SpeechHeight));
    }

    [Theory]
    [InlineData(32, 32, 1, 120, 56 + 80)]
    [InlineData(100, 100, 8, 480, 56 + 480)]
    [InlineData(100, 400, 1, 120, 56 + 400)]
    public void Sprites_are_kept_between_80_and_480_and_windows_at_least_120_wide(int cellWidth, int cellHeight, double scale, int width, int height)
    {
        var bounds = Create(new(cellWidth, cellHeight), scale).Frame.Bounds;
        Assert.Equal((width, height), (bounds.Width, bounds.Height));
    }

    [Theory]
    [InlineData(1.1, 132, 150)]
    [InlineData(1.5, 180, 204)]
    [InlineData(2, 240, 272)]
    public void Pixels_follow_the_display_scale(double scale, int width, int height)
    {
        displays.Primary = Full with { Scale = scale };
        var frame = Create(new(32, 32), scale: 1).Frame;
        Assert.Equal((width, height, (int)Math.Ceiling(56 * scale)), (frame.Bounds.Width, frame.Bounds.Height, frame.SpeechHeight));
    }

    [Fact]
    public void Pets_shrink_to_fit_the_work_area()
    {
        displays.Primary = new(new(0, 0, 800, 600), 2);
        settings.Update(current => current with { SizePercent = current.SizePercent.Add("cat", 200) });
        var bounds = Create(new(300, 400), scale: 1).Frame.Bounds;
        Assert.Equal((366, 600, 0), (bounds.Width, bounds.Height, bounds.Y));
    }

    [Theory]
    [InlineData(1, 48, 24)]
    [InlineData(2, 96, 48)]
    public void Pets_start_and_return_to_the_corner_of_the_primary_display(double scale, int right, int bottom)
    {
        displays.Primary = new(new(100, 50, 1920, 1040), scale);
        var actor = Create();
        AssertInCorner();
        Drag(actor, -300, -200);
        actor.Recall();
        AssertInCorner();

        void AssertInCorner() => Assert.Equal((2020 - right, 1090 - bottom), (actor.Frame.Bounds.Right, actor.Frame.Bounds.Bottom));
    }

    [Fact]
    public void Arranged_pets_stand_in_rows()
    {
        displays.Primary = new(new(-1920, 0, 1000, 1000), 1);
        var actor = Create(new(150, 150));
        var places = Enumerable.Range(0, 7).Select(slot =>
        {
            actor.Arrange(slot);
            return new PixelPoint(actor.Frame.Bounds.X + 1920, actor.Frame.Bounds.Bottom);
        });
        Assert.Equal([new(0, 1000), new(200, 1000), new(400, 1000), new(600, 1000), new(800, 1000), new(0, 800), new(200, 800)], places);
    }

    [Fact]
    public void Arranging_uses_the_size_for_the_primary_display()
    {
        Display second = new(new(1920, 0, 3840, 2080), 2);
        displays.Others = [second];
        var actor = Create(new(150, 150));
        Drag(actor, 1500, 0);
        Assert.Equal(300, actor.Frame.Bounds.Width);
        actor.Arrange(1);
        Assert.Equal(new PixelRect(200, 1040 - 206, 150, 206), actor.Frame.Bounds);
    }

    [Fact]
    public void Size_changes_apply_at_once_and_keep_the_feet_in_place()
    {
        var actor = Create(new(200, 200));
        Drag(actor, -500, -100);
        var before = actor.Frame.Bounds;
        int redraws = 0;
        actor.Invalidated += () => redraws++;

        settings.Update(current => current with { SizePercent = current.SizePercent.SetItem("cat", 50) });
        var small = actor.Frame.Bounds;
        Assert.Equal((120, 156, before.Bottom, 1), (small.Width, small.Height, small.Bottom, redraws));
        Assert.Equal(before.X + 40, small.X);

        settings.Update(current => current with { SizePercent = current.SizePercent.Remove("cat") });
        Assert.Equal(before, actor.Frame.Bounds);

        actor.Dispose();
        settings.Update(current => current with { SizePercent = current.SizePercent.SetItem("cat", 200) });
        Assert.Equal((before, 2), (actor.Frame.Bounds, redraws));
    }

    [Fact]
    public void A_changed_display_moves_the_pet_back_inside()
    {
        var actor = Create();
        displays.Primary = new(new(0, 0, 1280, 680), 1.5);
        var bounds = actor.Tick().Bounds;
        Assert.Equal((1280, 680, 180), (bounds.Right, bounds.Bottom, bounds.Width));
    }

    static readonly Display Large = new(new(0, 0, 3840, 2080), 1.5), Placeholder = new(new(0, 0, 1024, 728), 1);

    [Fact]
    public void A_pet_returns_when_its_display_has_its_old_size_again()
    {
        displays.Primary = Large;
        var actor = Create();
        Drag(actor, -200, -300);
        var before = actor.Tick().Bounds;

        // Windows changes the resolution, the scale and the taskbar one after the other.
        foreach (var step in (Display[])[Placeholder with { Scale = 1.5 }, new(new(0, 0, 1024, 768), 1), Placeholder])
        {
            displays.Primary = step;
            Assert.True(step.WorkArea.Contains(actor.Tick().Bounds));
        }
        // Being able to walk there must not make the pet forget where it came from.
        Run(actor, 30);
        Assert.True(Placeholder.WorkArea.Contains(actor.Frame.Bounds));

        displays.Primary = Large;
        Assert.Equal(before, actor.Tick().Bounds);
        Assert.Equal(before, actor.Tick().Bounds);
    }

    [Theory]
    [InlineData(1920, 0)]
    [InlineData(0, 1040)]
    [InlineData(-1920, 0)]
    public void A_pet_returns_to_a_monitor_that_was_unplugged(int x, int y)
    {
        Display second = new(new(x, y, 1920, 1040), 1.25);
        displays.Others = [second];
        var actor = Create();
        DragTo(actor, new(x + 960, y + 1040));
        var before = actor.Tick().Bounds;
        Assert.Equal(y + 1040, before.Bottom);

        displays.Others = [];
        Assert.True(Full.WorkArea.Contains(actor.Tick().Bounds));
        displays.Primary = Placeholder;
        Assert.True(Placeholder.WorkArea.Contains(actor.Tick().Bounds));
        displays.Primary = Full;
        Assert.True(Full.WorkArea.Contains(actor.Tick().Bounds));

        displays.Others = [second];
        Assert.Equal(before, actor.Tick().Bounds);
    }

    [Theory]
    [InlineData("drag")]
    [InlineData("recall")]
    [InlineData("arrange")]
    public void A_pet_that_was_put_somewhere_else_meanwhile_stays_there(string how)
    {
        displays.Primary = Large;
        var actor = Create();
        displays.Primary = Placeholder;
        actor.Tick();
        switch (how)
        {
            case "drag": Drag(actor, -300, -100); break;
            case "recall": actor.Recall(); break;
            case "arrange": actor.Arrange(1); break;
        }
        var chosen = Center(actor);
        displays.Primary = Large with { Scale = 1 };
        actor.Tick();
        Assert.Equal(chosen, Center(actor));
    }

    [Fact]
    public void A_click_does_not_change_where_a_pet_returns_to()
    {
        displays.Primary = Large;
        var actor = Create();
        var before = actor.Frame.Bounds;
        displays.Primary = Placeholder;
        actor.Tick();
        actor.BeginPress(Center(actor));
        Assert.True(actor.EndPress());
        displays.Primary = Large;
        Assert.Equal(before, actor.Tick().Bounds);
    }

    [Fact]
    public void A_pet_stays_when_a_changed_display_still_has_room_for_it()
    {
        var actor = Create();
        Drag(actor, -500, -300);
        displays.Primary = Full with { WorkArea = new(0, 0, 1920, 1000) };
        int start = actor.Tick().Bounds.X;
        Run(actor, 11);
        var walked = actor.Frame.Bounds;
        Assert.NotEqual(start, walked.X);
        displays.Primary = Full;
        Assert.Equal(walked, actor.Tick().Bounds);
    }

    // ---- Dragging

    [Fact]
    public void A_short_press_is_a_click()
    {
        var actor = Create();
        var before = actor.Frame.Bounds;
        var pointer = Center(actor);
        actor.BeginPress(pointer);
        actor.DragTo(new(pointer.X + 2, pointer.Y - 2));
        Assert.True(actor.EndPress());
        Assert.Equal(before, actor.Frame.Bounds);
        Assert.False(actor.EndPress());

        actor.BeginPress(pointer);
        Assert.False(actor.EndPress(cancelled: true));
    }

    [Fact]
    public void Dragging_moves_the_pet_and_freezes_it()
    {
        var actor = Create();
        time.Advance(TimeSpan.FromMilliseconds(125));
        var before = actor.Tick();
        var pointer = Center(actor);
        int redraws = 0;
        actor.Invalidated += () => redraws++;
        actor.BeginPress(pointer);
        actor.DragTo(new(pointer.X - 48, pointer.Y - 90));
        Assert.Equal((before.Bounds.X - 48, before.Bounds.Y - 90, 1), (actor.Frame.Bounds.X, actor.Frame.Bounds.Y, redraws));
        Run(actor, 20);
        Assert.Equal(before.ClipFrame, actor.Frame.ClipFrame);
        Assert.False(actor.EndPress());
        Assert.Equal((before.Bounds.X - 48, before.ClipFrame, "idle"), (actor.Frame.Bounds.X, actor.Frame.ClipFrame, actor.Frame.Clip.Name));
        // The time spent holding the pet is not made up for.
        time.Advance(TimeSpan.FromMilliseconds(125));
        Assert.Equal(before.ClipFrame + 1, actor.Tick().ClipFrame);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    public void The_drag_threshold_follows_the_display_scale(double scale, int distance)
    {
        displays.Primary = Full with { Scale = scale };
        var actor = Create();
        int x = actor.Frame.Bounds.X;
        var pointer = Center(actor);
        actor.BeginPress(pointer);
        actor.DragTo(new(pointer.X - distance + 1, pointer.Y));
        Assert.Equal(x, actor.Frame.Bounds.X);
        actor.DragTo(new(pointer.X - distance, pointer.Y));
        Assert.Equal(x - distance, actor.Frame.Bounds.X);
    }

    [Fact]
    public void The_grabbed_spot_stays_under_the_pointer_across_scales()
    {
        displays.Others = [new(new(-1920, -100, 1920, 1080), 1.5)];
        var actor = Create(new(200, 200));
        var start = actor.Frame.Bounds;
        actor.BeginPress(new(start.X + 80, start.Y + 120));

        actor.DragTo(new(-850, 450));
        Assert.Equal(new PixelRect(-970, 270, 300, 384), actor.Frame.Bounds);
        actor.DragTo(new(850, 450));
        Assert.Equal(new PixelRect(770, 330, 200, 256), actor.Frame.Bounds);
        actor.DragTo(new(-12, 940));
        Assert.Equal(new PixelRect(-300, 596, 300, 384), actor.Frame.Bounds);
    }

    // ---- Gravity

    [Fact]
    public void Gravity_pulls_the_pet_down_and_applies_at_once()
    {
        var actor = Create();
        actor.Recall();
        Drag(actor, 0, -500);
        int top = actor.Frame.Bounds.Y;
        Run(actor, 1);
        Assert.Equal(top, actor.Frame.Bounds.Y);

        settings.Update(current => current with { Gravity = true });
        Assert.Equal(TimeSpan.FromMilliseconds(16), actor.Frame.Next);
        Run(actor, .32, frame => Assert.Equal(16, frame.Next.TotalMilliseconds));
        Assert.Equal(130, actor.Frame.Bounds.Y - top);
        bool landed = false, rebounded = false;
        Run(actor, 3, frame =>
        {
            Assert.True(Full.WorkArea.Contains(frame.Bounds));
            if (frame.Squash > .2) landed = true;
            if (landed && frame.Bounds.Bottom < Full.WorkArea.Bottom - 50) rebounded = true;
        });
        Assert.True(rebounded);
        Assert.Equal(0, actor.Frame.Squash);
        Assert.Equal(1040, actor.Frame.Bounds.Bottom);
        Assert.True(actor.Frame.Next > TimeSpan.FromMilliseconds(16));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 1)]
    [InlineData(1, double.NaN)]
    public void Gravity_follows_its_scale_and_the_display(double display, double scale)
    {
        displays.Primary = Full with { Scale = display };
        settings.Update(current => current with { Gravity = true, GravityScale = scale });
        var actor = Create();
        Drag(actor, 0, -600);
        int top = actor.Frame.Bounds.Y;
        time.Advance(TimeSpan.FromMilliseconds(200));
        double factor = display * (double.IsNaN(scale) ? 1 : scale);
        Assert.Equal(top + (int)Math.Round(.65 * factor * 12.5 * 12.5 / 2), actor.Tick().Bounds.Y);
    }

    [Fact]
    public void The_last_part_of_a_drag_sets_the_throw_and_disabling_gravity_cancels_it()
    {
        settings.Update(s => s with { Gravity = true, FreeMovement = false });
        var actor = Create();
        actor.BeginPress(Center(actor));
        actor.DragTo(new(700, 500));
        time.Advance(TimeSpan.FromSeconds(1));
        actor.DragTo(new(800, 500));
        time.Advance(TimeSpan.FromMilliseconds(80));
        actor.DragTo(new(840, 460));
        Assert.False(actor.EndPress(release: new(848, 452)));
        var start = Center(actor);
        Run(actor, .08);
        Assert.InRange(Center(actor).X - start.X, 42, 45);
        Assert.InRange(Center(actor).Y - start.Y, -41, -39);
        settings.Update(s => s with { Gravity = false });
        var stopped = actor.Frame.Bounds;
        Run(actor, 1, frame => Assert.Equal(stopped, frame.Bounds));
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 120)]
    public void Cancelling_or_holding_a_drag_drops_without_throwing(bool cancelled, int pause)
    {
        settings.Update(s => s with { Gravity = true });
        var actor = Create();
        actor.BeginPress(Center(actor));
        time.Advance(TimeSpan.FromMilliseconds(45));
        actor.DragTo(new(700, 500));
        time.Advance(TimeSpan.FromMilliseconds(pause));
        Assert.False(actor.EndPress(cancelled));
        Run(actor, .16);
        Assert.Equal(new PixelPoint(700, 532), Center(actor));
    }

    [Fact]
    public void A_horizontal_throw_along_the_floor_keeps_ticking_until_it_stops()
    {
        settings.Update(s => s with { Gravity = true });
        var actor = Create();
        actor.Arrange(0);
        var p = Center(actor);
        actor.BeginPress(p);
        time.Advance(TimeSpan.FromMilliseconds(80));
        actor.DragTo(new(p.X + 80, p.Y));
        actor.EndPress();
        Assert.Equal(16, actor.Frame.Next.TotalMilliseconds);
        Run(actor, .1);
        Assert.True(Center(actor).X > p.X + 160);
        Run(actor, 2);
        var rest = actor.Frame.Bounds;
        Assert.Equal(Full.WorkArea.Bottom, rest.Bottom);
        Assert.True(actor.Frame.Next.TotalMilliseconds > 16);
        Run(actor, 1, f => Assert.Equal(rest, f.Bounds));
    }

    // ---- Roaming

    [Fact]
    public void Pets_walk_now_and_then()
    {
        var actor = Create();
        int start = actor.Frame.Bounds.X;
        Run(actor, 7.8, frame => Assert.Equal(("idle", start), (frame.Clip.Name, frame.Bounds.X)));
        // The lowest random numbers: three seconds of walking, nine seconds of rest.
        Run(actor, .4);
        Assert.Equal(("walkLeft", false, 16d), (actor.Frame.Clip.Name, actor.Frame.Mirrored, actor.Frame.Next.TotalMilliseconds));
        Run(actor, 3);
        Assert.Equal("idle", actor.Frame.Clip.Name);
        Assert.Equal(start - 3 * 56, actor.Frame.Bounds.X, 3.0);
        int stopped = actor.Frame.Bounds.X;
        Run(actor, 8.5, frame => Assert.Equal(stopped, frame.Bounds.X));
        Run(actor, 1);
        Assert.Equal("walkLeft", actor.Frame.Clip.Name);
    }

    [Fact]
    public void Pets_turn_around_at_the_edge()
    {
        var actor = Create();
        actor.Arrange(0);
        Run(actor, 8.5);
        Assert.Equal("walkRight", actor.Frame.Clip.Name);
        Assert.True(actor.Frame.Bounds.X > 0);
    }

    [Fact]
    public void Only_a_neutral_walk_clip_is_mirrored_and_only_to_the_left()
    {
        var actor = Create(clips: [Clip("idle"), Clip("walk")]);
        actor.Arrange(2);
        List<(int X, bool Mirrored)> steps = [];
        Run(actor, 60, frame => { if (frame.Clip.Name == "walk") steps.Add((frame.Bounds.X, frame.Mirrored)); });
        Assert.Contains(steps, step => step.Mirrored);
        Assert.Contains(steps, step => !step.Mirrored);
        foreach (var (now, next) in steps.Zip(steps.Skip(1)).Where(pair => pair.First.X > 1 && pair.Second.X > 1))
            Assert.Equal(next.X < now.X, next.X != now.X && next.Mirrored);

        actor.Preview("walk");
        Assert.False(actor.Frame.Mirrored);
    }

    [Fact]
    public void Pets_without_a_walk_clip_stay_where_they_are()
    {
        var actor = Create(clips: [Clip("idle"), Clip("sleep")]);
        int x = actor.Frame.Bounds.X;
        Run(actor, 60, frame => Assert.Equal(("idle", x), (frame.Clip.Name, frame.Bounds.X)));
    }

    public static TheoryData<string> ReasonsToStay => ["setting", "anchored", "sleeping", "agent", "preview"];

    [Theory, MemberData(nameof(ReasonsToStay))]
    public void Roaming_has_to_be_allowed(string reason)
    {
        var actor = Create();
        Run(actor, 8.5);
        Assert.Equal("walkLeft", actor.Frame.Clip.Name);
        switch (reason)
        {
            case "setting": settings.Update(current => current with { FreeMovement = false }); break;
            case "anchored": actor.Anchored = true; break;
            case "sleeping": actor.ToggleSleep(); break;
            case "agent": actor.Present("work"); break;
            case "preview": actor.Preview("interact"); break;
        }
        int x = actor.Tick().Bounds.X, frames = 0;
        PetFrame last = actor.Frame;
        Run(actor, 60, frame =>
        {
            Assert.Equal(x, frame.Bounds.X);
            if (frame.ClipFrame != last.ClipFrame) frames++;
            last = frame;
        });
        Assert.True(frames > 100, "The animation keeps running");
    }

    [Fact]
    public void Letting_go_of_the_anchor_starts_with_a_rest()
    {
        var actor = Create();
        actor.Anchored = true;
        Run(actor, 30);
        actor.Anchored = false;
        int x = actor.Frame.Bounds.X;
        Run(actor, 7.8, frame => Assert.Equal(x, frame.Bounds.X));
        Run(actor, 1);
        Assert.NotEqual(x, actor.Frame.Bounds.X);
    }

    // ---- Moods

    [Fact]
    public void Poking_wakes_and_amuses_the_pet()
    {
        var actor = Create();
        actor.ToggleSleep();
        Assert.Equal((true, "sleep"), (actor.IsSleeping, actor.Frame.Clip.Name));
        actor.Poke("I'm here!");
        Assert.Equal((false, "interact", "I'm here!"), (actor.IsSleeping, actor.Frame.Clip.Name, actor.Frame.Speech));
        Run(actor, 1.5);
        Assert.Equal("interact", actor.Frame.Clip.Name);
        Run(actor, .3);
        Assert.Equal("idle", actor.Frame.Clip.Name);
    }

    [Fact]
    public void Agent_activity_replaces_normal_life()
    {
        var actor = Create();
        int redraws = 0;
        actor.Invalidated += () => redraws++;
        actor.Present("work");
        actor.Present("work");
        Assert.Equal(("work", 1), (actor.Frame.Clip.Name, redraws));
        actor.Present("unknown");
        Assert.Equal("idle", actor.Frame.Clip.Name);
        actor.ToggleSleep();
        actor.Present("work");
        Assert.Equal("sleep", actor.Frame.Clip.Name);
        actor.Present("permission");
        Assert.Equal("permission", actor.Frame.Clip.Name);
        actor.Present(null);
        Assert.Equal("sleep", actor.Frame.Clip.Name);
        actor.ToggleSleep();
        Assert.Equal("idle", actor.Frame.Clip.Name);
    }

    [Fact]
    public void Previews_win_over_everything_else()
    {
        var actor = Create();
        actor.Present("work");
        actor.ToggleSleep();
        actor.Preview("interact");
        Assert.Equal(("interact", false), (actor.Frame.Clip.Name, actor.IsSleeping));
        actor.Preview(null);
        Assert.Equal("work", actor.Frame.Clip.Name);
    }

    [Fact]
    public void An_open_menu_freezes_the_pet()
    {
        var actor = Create();
        Run(actor, 8.5);
        actor.Paused = true;
        var frozen = actor.Tick();
        Run(actor, 2, frame => Assert.Equal((frozen.Bounds, frozen.ClipFrame, frozen.Clip), (frame.Bounds, frame.ClipFrame, frame.Clip)));
        int redraws = 0;
        actor.Invalidated += () => redraws++;
        actor.Paused = false;
        Assert.Equal((1, frozen.Bounds), (redraws, actor.Frame.Bounds));
    }

    [Fact]
    public void Becoming_another_pet_keeps_the_place_and_the_agents_activity()
    {
        var actor = Create(new(200, 200));
        Drag(actor, -500, -300);
        var before = actor.Frame.Bounds;
        actor.ToggleSleep();
        actor.Say("bye");
        actor.Become(Pet("dog", new(200, 200)));
        Assert.Equal(("dog", false, "idle", null, before),
            (actor.Pet.Id, actor.IsSleeping, actor.Frame.Clip.Name, actor.Frame.Speech, actor.Frame.Bounds));
        actor.Present("work");
        actor.Become(Pet("bird", new(100, 100)));
        Assert.Equal(("work", before.Bottom), (actor.Frame.Clip.Name, actor.Frame.Bounds.Bottom));
    }

    [Fact]
    public void Each_pet_has_its_own_size_setting()
    {
        settings.Update(current => current with { SizePercent = current.SizePercent.Add("dog", 150) });
        var actor = Create(new(200, 200));
        Assert.Equal(200, actor.Frame.Bounds.Width);
        actor.Become(Pet("dog", new(200, 200)));
        Assert.Equal(300, actor.Frame.Bounds.Width);
    }

    // ---- Speech

    [Fact]
    public void Speech_ends_after_five_seconds()
    {
        var actor = Create();
        actor.Say("hello");
        Assert.Equal("hello", actor.Frame.Speech);
        Run(actor, 4.9);
        Assert.Equal("hello", actor.Frame.Speech);
        Run(actor, .11);
        Assert.Null(actor.Frame.Speech);
        actor.Say("  ");
        Assert.Null(actor.Frame.Speech);
    }

    [Fact]
    public void Speech_ends_even_while_the_pet_is_held()
    {
        var actor = Create();
        actor.Say("hello");
        actor.BeginPress(Center(actor));
        Run(actor, 5.01);
        Assert.Null(actor.Frame.Speech);
    }

    [Fact]
    public void Long_speech_is_cut_between_characters()
    {
        var actor = Create();
        actor.Say(new string('a', 500));
        Assert.Equal(180, actor.Frame.Speech!.Length);
        actor.Say(new string('a', 179) + "😀 more");
        Assert.Equal(new string('a', 179), actor.Frame.Speech);
        actor.Say(new string('a', 178) + "😀 more");
        Assert.Equal(new string('a', 178) + "😀", actor.Frame.Speech);
    }

    [Fact]
    public void Quotes_do_not_repeat_and_fall_back()
    {
        var actor = Create(quotes: Quotes((QuoteCategory.Done, ["a", "b"])));
        List<string?> said = [];
        for (int i = 0; i < 6; i++)
        {
            Assert.True(actor.SayQuote(QuoteCategory.Done));
            said.Add(actor.Frame.Speech);
        }
        Assert.All(said.Zip(said.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
        Assert.True(actor.SayQuote(QuoteCategory.Error, "fallback"));
        Assert.Equal("fallback", actor.Frame.Speech);
        Assert.False(actor.SayQuote(QuoteCategory.Error));
        Assert.Equal("fallback", actor.Frame.Speech);
    }

    [Fact]
    public void Idle_pets_speak_every_few_minutes()
    {
        var actor = Create(quotes: Quotes((QuoteCategory.Idle, ["break?"])));
        Assert.Equal([120, 240, 360], SpokenAt(actor, 400));
    }

    [Fact]
    public void Random_waits_stay_in_their_range()
    {
        var actor = Create(quotes: Quotes((QuoteCategory.Idle, ["x"])), random: new(5));
        var spoken = SpokenAt(actor, 1500);
        Assert.True(spoken.Count >= 4);
        Assert.All(spoken.Zip(spoken.Prepend(0)), pair => Assert.InRange(pair.First - pair.Second, 119, 301));
    }

    [Theory]
    [InlineData("sleeping")]
    [InlineData("agent")]
    [InlineData("preview")]
    [InlineData("speech")]
    public void Busy_pets_skip_their_idle_quote(string reason)
    {
        var actor = Create(quotes: Quotes((QuoteCategory.Idle, ["break?"])));
        Run(actor, 118);
        switch (reason)
        {
            case "sleeping": actor.ToggleSleep(); break;
            case "agent": actor.Present("work"); break;
            case "preview": actor.Preview("work"); break;
            case "speech": actor.Say("busy"); break;
        }
        Run(actor, 10, frame => Assert.NotEqual("break?", frame.Speech));
    }

    // ---- Helpers

    PetActor Create(PixelSize? cell = null, double scale = 1, ImmutableArray<AnimationClip> clips = default,
        QuoteBook? quotes = null, Random? random = null) =>
        new(Pet("cat", cell ?? new(100, 100), scale, clips, quotes), settings, displays, time, random ?? new LowestRandom());

    static AnimationClip Clip(string name) => new(name, [0, 1, 2, 3], 8);

    static PetDefinition Pet(string id, PixelSize cell, double scale = 1, ImmutableArray<AnimationClip> clips = default, QuoteBook? quotes = null)
    {
        if (clips.IsDefault)
            clips = [.. new[] { "idle", "walkLeft", "walkRight", "sleep", "interact", "work", "permission" }.Select(Clip)];
        return new()
        {
            Id = id, Name = id, SheetPath = "", Sheet = new(cell.Width * 4, cell.Height), Cell = cell, Scale = scale,
            Clips = clips, DefaultClip = clips[0], Quotes = quotes ?? QuoteBook.Empty
        };
    }

    static QuoteBook Quotes(params (QuoteCategory Category, ImmutableArray<string> Lines)[] quotes) =>
        new(quotes.ToImmutableDictionary(entry => entry.Category, entry => entry.Lines));

    static PixelPoint Center(PetActor actor) =>
        new(actor.Frame.Bounds.X + actor.Frame.Bounds.Width / 2, actor.Frame.Bounds.Y + actor.Frame.Bounds.Height / 2);

    static void Drag(PetActor actor, int x, int y)
    {
        var pointer = Center(actor);
        DragTo(actor, new(pointer.X + x, pointer.Y + y));
    }

    static void DragTo(PetActor actor, PixelPoint pointer)
    {
        actor.BeginPress(Center(actor));
        actor.DragTo(pointer);
        actor.EndPress();
    }

    /// <summary>Ticks the way a client does, whenever the last frame asked for it, and once at the very end.</summary>
    void Run(PetActor actor, double seconds, Action<PetFrame>? watch = null)
    {
        var end = time.GetUtcNow() + TimeSpan.FromSeconds(seconds);
        while (end - time.GetUtcNow() is { Ticks: > 0 } left)
        {
            time.Advance(actor.Frame.Next < left ? actor.Frame.Next : left);
            var frame = actor.Tick();
            watch?.Invoke(frame);
        }
    }

    List<double> SpokenAt(PetActor actor, double seconds)
    {
        List<double> spoken = [];
        var start = time.GetUtcNow();
        string? last = null;
        Run(actor, seconds, frame =>
        {
            if (frame.Speech != null && last == null) spoken.Add(Math.Floor((time.GetUtcNow() - start).TotalSeconds));
            last = frame.Speech;
        });
        return spoken;
    }

    sealed class LowestRandom : Random
    {
        public override int Next(int maxValue) => 0;
        public override int Next(int minValue, int maxValue) => minValue;
    }

    sealed class Displays(Display primary) : IDisplayMap, IWindowMap
    {
        public PixelRect? Host { get; set; }
        public PixelRect? Foreground { get; set; }
        public IEnumerable<WindowId> Windows() => [new(2, 2), new(1, 1)];
        public PixelRect? BoundsOf(WindowId window) => window.Handle == 1 ? Host : Foreground;

        public Display Primary { get; set; } = primary;
        public ImmutableArray<Display> Others { get; set; } = [];

        public Display Nearest(PixelPoint point) => Others.Prepend(Primary).MinBy(display =>
        {
            var nearest = display.WorkArea.Clamp(point, new(1, 1));
            return Math.Abs(nearest.X - point.X) + Math.Abs(nearest.Y - point.Y);
        });
    }
}
