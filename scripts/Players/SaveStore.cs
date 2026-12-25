using System;
using System.IO;
using System.Text.Json;
using Good.Family.Client;
using Good.Frame.Players;

namespace GoodGulp.Players;

/// <summary>One save file per player, in Good.Frame's folder per profile ID. A failed write leaves the old save intact.</summary>
public sealed class SaveStore(string root)
{
    private const string FileName = "save.json";
    private readonly PlayerFolders _folders = new(root);

    /// <summary>The player's save, or a new one. Throws rather than replace a save it cannot read.</summary>
    public PlayerSave Load(Guid player) => _folders.Find(player) is { } folder ? Read(folder) : new PlayerSave();

    public void Save(Guid player, PlayerSave save)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(save, SaveJson.Default.PlayerSave);
        // Someone who never played gets no folder. It would look like progress when saves are adopted.
        if (_folders.Find(player) is null && bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(new PlayerSave(), SaveJson.Default.PlayerSave)))
            return;

        var path = Path.Combine(_folders.Open(player), FileName);
        if (File.Exists(path) && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(path)))
            return;
        using (var file = File.Create(path + ".tmp"))
        {
            file.Write(bytes);
            file.Flush(flushToDisk: true);
        }
        if (File.Exists(path) && TryParse(path, out _))
            File.Copy(path, path + ".bak", overwrite: true);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public MigrationResult Migrate(MigrationRequest request) => _folders.Migrate(request);

    private static PlayerSave Read(string folder)
    {
        var path = Path.Combine(folder, FileName);
        if (TryParse(path, out var save) || TryParse(path + ".bak", out save))
            return save!;
        throw new InvalidDataException("The save is damaged.");
    }

    private static bool TryParse(string path, out PlayerSave? save)
    {
        save = null;
        if (!File.Exists(path))
            return false;
        try
        {
            save = JsonSerializer.Deserialize(File.ReadAllBytes(path), SaveJson.Default.PlayerSave);
        }
        catch (JsonException)
        {
            return false;
        }
        if (save?.Version > PlayerSave.CurrentVersion)
            throw new InvalidDataException("The save was made by a newer version of Good Gulp.");
        return save is { Version: > 0, Settings: not null, Records: not null, Rounds: not null, Achievements: not null, Frames: not null, Tray: not null };
    }
}
