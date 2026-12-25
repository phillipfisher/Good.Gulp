using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Good.Family.Client;
using Good.Family.Core;

namespace GoodGulp.Players;

/// <summary>Good Gulp's side of the Good Family contract: opens and stores the save of whoever is playing.</summary>
public sealed class PlayerHost(SaveStore store) : IGameProfileHost
{
    private Guid? _player;

    /// <summary>The save of the running session.</summary>
    public PlayerSave Save { get; set; } = new();

    /// <summary>Adds what only the running game knows, such as the unfinished round.</summary>
    public Func<PlayerSave, PlayerSave> Capture { get; set; } = save => save;

    /// <summary>Play has to stop now; the save is already stored.</summary>
    public event Action? Closed;

    /// <summary>The last background save failed, so closing the app now would lose progress.</summary>
    public bool HasUnsavedProgress { get; private set; }

    public PlayerSave? Peek(Guid profileId)
    {
        try
        {
            return store.Load(profileId);
        }
        catch (Exception)
        {
            return null; // selecting this player explains the problem
        }
    }

    public Task<GameProfileInfo> GetInfoAsync(Guid profileId, CancellationToken cancellationToken)
    {
        // Frame stays empty: AvatarFrame needs a MAUI ImageSource. The picker draws frames from Peek instead.
        var cleared = Peek(profileId)?.Records.Count ?? 0;
        return Task.FromResult(new GameProfileInfo(cleared == 0 ? null : Strings.TraysCleared(cleared, Trays.All.Count)));
    }

    public Task LoadAsync(ProfileSummary profile, CancellationToken cancellationToken)
    {
        Save = store.Load(profile.Id);
        _player = profile.Id;
        HasUnsavedProgress = false;
        return Task.CompletedTask;
    }

    public Task SaveAsync(Guid profileId, CancellationToken cancellationToken)
    {
        Store(profileId);
        return Task.CompletedTask;
    }

    public Task SaveAndCloseAsync(Guid profileId, SessionEndReason reason, CancellationToken cancellationToken)
    {
        Store(profileId);
        _player = null;
        Save = new PlayerSave();
        Closed?.Invoke();
        return Task.CompletedTask;
    }

    public Task<MigrationResult> MigrateAsync(MigrationRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(store.Migrate(request));

    /// <summary>Stores a change at once, for example a setting. A failure is retried by the next save.</summary>
    public void TrySave()
    {
        try
        {
            if (_player is { } player)
                Store(player);
        }
        catch (Exception)
        {
            // Store has set HasUnsavedProgress.
        }
    }

    private void Store(Guid profileId)
    {
        if (_player != profileId)
            throw new InvalidOperationException("Another player's session is open.");
        HasUnsavedProgress = true;
        Save = Capture(Save);
        store.Save(profileId, Save);
        HasUnsavedProgress = false;
    }
}
