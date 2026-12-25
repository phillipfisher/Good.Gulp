using System;
using System.Collections.Generic;
using System.Linq;
using Good.Frame.Frames;

namespace GoodGulp.Players;

/// <summary>Each achievement also unlocks one avatar frame. IDs are permanent, because saves contain them.</summary>
public sealed record Achievement(string Id, string Name, string Goal, string FrameId, string FrameName);

public static class Achievements
{
    public const string Explorer = "explorer";

    public static IReadOnlyList<Achievement> All { get; } =
    [
        new("toy-tray", "Tidy Tray", "Clear the Toy Tray", "beads", "Bead Ring"),
        new("stack-tray", "Tower Tidy", "Clear the Towers", "blocks", "Block Ring"),
        new(Explorer, "Explorer", "Find every place on the Big Map in one trip", "trail", "Trail Ring"),
        new("explore-tray", "Whole Wide Map", "Clear the Big Map", "castle", "Castle Ring"),
    ];

    /// <summary>Records a cleared tray. Trays share their ID with the achievement for clearing them.</summary>
    public static PlayerSave Clear(PlayerSave save, string tray, float seconds)
    {
        var records = new SortedDictionary<string, TrayRecord>(save.Records);
        var old = records.GetValueOrDefault(tray);
        records[tray] = old is null ? new TrayRecord(1, seconds) : new TrayRecord(old.Clears + 1, MathF.Min(old.BestSeconds, seconds));
        return Earn(save with { Records = records }, tray);
    }

    /// <summary>Returns the same instance if it was already earned. Never equips the frame.</summary>
    public static PlayerSave Earn(PlayerSave save, string id)
    {
        if (save.Achievements.Contains(id) || All.FirstOrDefault(a => a.Id == id) is not { } achievement)
            return save;
        return WithFrames(save with { Achievements = [.. save.Achievements, id] }, FramesOf(save).Earn(achievement.FrameId));
    }

    public static PlayerSave Equip(PlayerSave save, string? frame) => WithFrames(save, FramesOf(save).Equip(frame));

    public static AvatarFrameState FramesOf(PlayerSave save) => new(save.Frames, save.EquippedFrame);

    private static PlayerSave WithFrames(PlayerSave save, AvatarFrameState frames) =>
        save with { Frames = frames.Earned, EquippedFrame = frames.Equipped };
}
