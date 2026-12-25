using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;
using Good.Family.Core;
using GoodGulp.Players;

namespace GoodGulp.Family;

/// <summary>
/// Everything a player sees while no session is running: loading, picker, PIN, extra time and recoverable errors.
/// Same flow and FamilyStrings as the official FamilyGatePage, which is a MAUI page. Every rule stays in FamilyClient.
/// </summary>
public sealed class FamilyGate(FamilyClient client, FamilyStrings text, Func<Guid, string?> frameOf, Func<bool> openFamilyApp, Action<Screen> show)
{
    private (FamilyClientState, Guid?)? _shown;
    private Screen? _picker;
    private string? _notice;
    private bool _refreshing;
    private bool _noticeIsGood;

    /// <summary>Call when play starts, so that the gate begins anew the next time.</summary>
    public void Reset() => _shown = null;

    public async Task UpdateAsync()
    {
        var now = (client.State, client.CurrentProfile?.Id);
        if (now == _shown)
        {
            // Same screen, newer data: refresh the picker but never disturb somebody typing a PIN.
            if (client.State == FamilyClientState.SelectingProfile && _picker is not null)
                await ShowPickerAsync(_notice, _noticeIsGood);
            return;
        }

        _shown = now;
        _picker = null;
        switch (client.State)
        {
            case FamilyClientState.SelectingProfile:
                await ShowPickerAsync(client.LastEndReason switch
                {
                    SessionEndReason.TimeExpired => text.TimeExpired,
                    SessionEndReason.Blocked => text.NowBlocked,
                    SessionEndReason.ProfileRemoved => text.ProfileRemoved,
                    SessionEndReason.StoreUnavailable => text.StoreInterrupted,
                    _ => null,
                });
                break;
            case FamilyClientState.Locked when client.CurrentProfile is { } profile:
                ShowPin(profile);
                break;
            case FamilyClientState.SaveFailed:
                ShowNotice(text.SaveFailedTitle, text.SaveFailed, (text.TryAgain, () => client.RetryAsync()));
                break;
            case FamilyClientState.StoreUnavailable:
                ShowNotice(text.StoreFailedTitle, client.StoreFailure?.Message ?? "",
                    (text.TryAgain, () => client.RetryAsync()),
                    (text.OpenFamily, () => Task.FromResult(openFamilyApp())));
                break;
            case FamilyClientState.MigrationConflict:
                ShowNotice(text.ConflictTitle, text.Conflict,
                    (text.KeepShared, () => client.ResolveMigrationAsync(MigrationResolution.KeepTarget)),
                    (text.UseLocal, () => client.ResolveMigrationAsync(MigrationResolution.UseSource)));
                break;
            default:
                var loading = new Screen();
                show(loading);
                loading.Title(Strings.Title);
                loading.Note(text.Loading);
                break;
        }
    }

    private void ShowNotice(string title, string body, params (string Text, Func<Task> Action)[] actions)
    {
        var screen = new Screen();
        show(screen);
        screen.Heading(title);
        screen.Alert(body);
        for (var i = 0; i < actions.Length; i++)
        {
            var action = actions[i].Action;
            Button button = null!;
            async void Run()
            {
                button.Disabled = true;
                await Quietly(action);
                if (GodotObject.IsInstanceValid(button))
                    button.Disabled = false;
            }
            button = i == 0 ? screen.Primary(actions[i].Text, Run) : screen.Secondary(actions[i].Text, Run);
        }
        screen.FocusFirst();
    }

    private async Task ShowPickerAsync(string? notice, bool isGood = false)
    {
        // Reading the picker can itself raise StateChanged, so nested refreshes are ignored.
        if (_refreshing)
            return;
        _refreshing = true;
        (_notice, _noticeIsGood) = (notice, isGood);
        try
        {
            if (await client.GetPickerAsync() is not { } model || client.State != FamilyClientState.SelectingProfile)
                return;
            var focused = _picker?.GetViewport()?.GuiGetFocusOwner()?.Name.ToString();
            var screen = _picker = new Screen();
            show(screen);
            screen.Title(text.ChoosePlayer);
            if (notice is not null)
                screen.Alert(notice).ThemeTypeVariation = isGood ? "" : "AlertLabel";
            if (model.NothingPlayable)
                screen.Paragraph(text.NothingPlayable);
            var cards = screen.Add(new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center });
            cards.AddThemeConstantOverride("h_separation", 16);
            cards.AddThemeConstantOverride("v_separation", 16);
            foreach (var card in model.Cards)
                cards.AddChild(Card(card, model.CanExtendTime));
            if (FamilyPlatforms.HasFamilyApp)
            {
                var missing = Screen.Text(text.FamilyMissing, "NoteLabel");
                missing.Visible = false;
                screen.Secondary(text.OpenFamily, () => missing.Visible = !openFamilyApp());
                screen.Add(missing);
            }
            if (focused is not null && screen.Body.FindChild(focused, true, false) is Control again)
                again.GrabFocus();
            else
                screen.FocusFirst();
        }
        catch (Exception e) when (e is FamilyStoreException or OperationCanceledException or ObjectDisposedException)
        {
            // The client has changed state, and the next update shows why.
        }
        finally
        {
            _refreshing = false;
        }
    }

    private VBoxContainer Card(ProfileCard card, bool canExtend)
    {
        var profile = card.Profile;
        var playable = profile.Access == ProfileAccess.Allowed;
        var status = profile.Access switch
        {
            ProfileAccess.Blocked => text.Blocked,
            ProfileAccess.TimeExhausted => text.OutOfTime,
            _ => profile.Remaining is { } left ? FamilyStrings.Text(text.TimeLeftFormat, text.Duration(left)) : null,
        };

        var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        var avatar = new AvatarView(130, frameOf(profile.Id));
        if (!playable)
            avatar.Modulate = new Color(Colors.White, 0.45f);
        _ = avatar.ShowAsync(profile.Avatar, () => client.GetPhotoAsync(profile.Id));
        lines.AddChild(avatar);
        lines.AddChild(Screen.Text(profile.HasPin ? $"{profile.Name} ({text.Protected})" : profile.Name, ""));
        if (card.Info.Progress is { } progress)
            lines.AddChild(Screen.Text(progress, "NoteLabel"));
        if (status is not null)
            lines.AddChild(Screen.Text(status, playable ? "NoteLabel" : "AlertLabel"));

        var button = Screen.MakeButton("", () => _ = SelectAsync(profile), "");
        button.Name = $"player-{profile.Id:N}";
        button.Disabled = !playable;
        button.AccessibilityName = string.Join(", ",
            new[] { profile.Name, profile.HasPin ? text.Protected : null, card.Info.Progress, status }.Where(s => s is not null));
        button.AddChild(lines);
        lines.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect, Control.LayoutPresetMode.KeepSize, 12);
        button.CustomMinimumSize = new Vector2(214, 0);
        lines.MinimumSizeChanged += () => button.CustomMinimumSize = new Vector2(214, lines.GetCombinedMinimumSize().Y + 24);

        var outer = new VBoxContainer();
        outer.AddChild(button);
        if (profile.Access == ProfileAccess.TimeExhausted && canExtend)
        {
            var add = Screen.MakeButton(text.AddTime, () => ShowExtend(profile), "");
            add.Name = $"add-time-{profile.Id:N}";
            add.AccessibilityName = $"{text.AddTime}, {profile.Name}";
            outer.AddChild(add);
        }
        return outer;
    }

    private async Task SelectAsync(ProfileSummary profile)
    {
        var result = await client.SelectAsync(profile.Id);
        if (result.Outcome == SelectOutcome.NeedsPin)
            ShowPin(profile);
        else if (Explain(result.Outcome) is { } message)
            await ShowPickerAsync(message);
    }

    private async void LeavePin()
    {
        await client.SwitchPlayerAsync();
        _shown = (client.State, client.CurrentProfile?.Id);
        await ShowPickerAsync(null);
    }

    private void ShowPin(ProfileSummary profile)
    {
        _picker = null;
        var screen = new Screen { Back = LeavePin };
        show(screen);
        var avatar = screen.Add(new AvatarView(130, frameOf(profile.Id)));
        _ = avatar.ShowAsync(profile.Avatar, () => client.GetPhotoAsync(profile.Id));
        screen.Heading(FamilyStrings.Text(text.EnterPinFormat, profile.Name));
        LineEdit entry = null!;
        Button button = null!;
        Label error = null!;
        RetryWait wait = null!;
        entry = screen.Pin(text.Pin, () => Submit());
        error = screen.Alert("");
        button = screen.Primary(text.Continue, () => Submit());
        screen.Secondary(text.SwitchPlayer, LeavePin);
        wait = new RetryWait(() => client.PinRetryDelay(profile.Id), text, button, error);
        screen.AddChild(wait);
        entry.Edit();

        async void Submit()
        {
            if (button.Disabled || entry.Text.Length == 0)
                return;
            button.Disabled = true;
            var pin = entry.Text;
            entry.Text = "";
            var result = await client.SelectWithPinAsync(profile.Id, pin);
            if (!GodotObject.IsInstanceValid(entry))
                return;
            if (result.Outcome is SelectOutcome.WrongPin or SelectOutcome.RetryLater)
            {
                wait.Start();
                entry.Edit();
                return;
            }
            button.Disabled = false;
            if (Explain(result.Outcome) is { } message)
                await ShowPickerAsync(message);
        }
    }

    private void ShowExtend(ProfileSummary profile)
    {
        _picker = null;
        void Cancel() => _ = ShowPickerAsync(null);
        var screen = new Screen { Back = Cancel };
        show(screen);
        screen.Heading(FamilyStrings.Text(text.AddTimeTitleFormat, profile.Name));
        screen.Note(text.AddTimeExplanation);
        var grant = TimeGrant.Choices[1];
        var group = new ButtonGroup();
        var choices = screen.Add(new HFlowContainer { Alignment = FlowContainer.AlignmentMode.Center });
        foreach (var choice in TimeGrant.Choices)
        {
            var name = choice.Minutes is { } minutes ? FamilyStrings.Text(text.MinutesFormat, minutes) : text.UnlimitedToday;
            var option = Screen.MakeButton(name, () => grant = choice, "");
            option.AutowrapMode = TextServer.AutowrapMode.Off;
            option.CustomMinimumSize = new Vector2(136, Screen.TouchSize);
            option.ToggleMode = true;
            option.Toggled += on => option.Text = on ? "✓ " + name : name;
            option.ButtonGroup = group;
            option.ButtonPressed = choice == grant;
            choices.AddChild(option);
        }
        LineEdit entry = null!;
        Button button = null!;
        Label error = null!;
        RetryWait wait = null!;
        entry = screen.Pin(text.FamilyPin, () => Submit());
        error = screen.Alert("");
        button = screen.Primary(text.AddTime, () => Submit());
        screen.Secondary(text.Back, Cancel);
        wait = new RetryWait(() => client.PinRetryDelay(null), text, button, error);
        screen.AddChild(wait);
        entry.Edit();

        async void Submit()
        {
            if (button.Disabled || entry.Text.Length == 0)
                return;
            button.Disabled = true;
            var pin = entry.Text;
            entry.Text = "";
            var result = await client.ExtendTimeAsync(profile.Id, pin, grant);
            if (result.Outcome == ExtendOutcome.Granted)
            {
                await ShowPickerAsync(result.Remaining is { } left ? FamilyStrings.Text(text.TimeAddedFormat, text.Duration(left)) : text.TimeAddedUnlimited, isGood: true);
                return;
            }
            if (!GodotObject.IsInstanceValid(entry))
                return;
            button.Disabled = false;
            if (result.Outcome is ExtendOutcome.WrongPin or ExtendOutcome.RetryLater)
            {
                wait.Start();
                entry.Edit();
            }
            else
                error.Text = result.Outcome switch
                {
                    ExtendOutcome.NoFamilyPin => text.NoFamilyPin,
                    ExtendOutcome.Blocked => text.Blocked,
                    ExtendOutcome.Unavailable => text.Unavailable,
                    _ => text.StoreFailedTitle,
                };
        }
    }

    private string? Explain(SelectOutcome outcome) => outcome switch
    {
        SelectOutcome.Blocked => text.Blocked,
        SelectOutcome.TimeExhausted => text.OutOfTime,
        SelectOutcome.Unavailable => text.Unavailable,
        SelectOutcome.LoadFailed => text.LoadFailed,
        _ => null,
    };

    private static async Task Quietly(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception e) when (e is FamilyStoreException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }
}

/// <summary>Disables a submit button and shows the seconds left. The delay itself lives in the client.</summary>
public partial class RetryWait : Node
{
    private readonly Func<TimeSpan> _remaining = () => TimeSpan.Zero;
    private readonly FamilyStrings _text = new();
    private readonly Button _button = null!;
    private readonly Label _message = null!;

    public RetryWait() { }

    public RetryWait(Func<TimeSpan> remaining, FamilyStrings text, Button button, Label message) =>
        (_remaining, _text, _button, _message) = (remaining, text, button, message);

    public override void _Ready() => Start();

    public void Start()
    {
        SetProcess(_remaining() > TimeSpan.Zero);
        if (IsProcessing())
            _Process(0);
    }

    public override void _Process(double delta)
    {
        var left = _remaining();
        var waiting = left > TimeSpan.Zero;
        _button.Disabled = waiting;
        var message = waiting
            ? $"{_text.WrongPin} {FamilyStrings.Text(_text.RetryFormat, FamilyStrings.Text(_text.Seconds, (int)Math.Ceiling(left.TotalSeconds)))}"
            : "";
        if (_message.Text != message)
            _message.Text = message;
        SetProcess(waiting);
    }
}
