using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Good.Family.Client;
using Good.Frame.Frames;
using GoodGulp.Family;
using GoodGulp.Players;

namespace GoodGulp;

/// <summary>
/// Good Gulp's counterpart of GoodFrameShell, which needs MAUI: shows the family screens until a session runs, then the
/// game, and returns as soon as the session ends for any reason. Who may play, and for how long, is up to FamilyClient.
/// </summary>
public partial class App : Node
{
    /// <summary>Permanent, from Good.Frame's catalog.</summary>
    public const string GameId = "good-gulp";

    private readonly CanvasLayer _layer = new() { Layer = 10 };
    private readonly Control _root = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
    private readonly Queue<Achievement> _rewards = new();
    private PlayerHost _host = null!;
    private IFamilyStoreLocator _locator = null!;
    private FamilyGate _gate = null!;
    private Menus _menus = null!;
    private Control? _warning;
    private int _shownSession;
    private bool _playing;    // a tray is on screen, rather than a menu
    private bool _foreground = true;
    private bool _closing;
    private bool _warnedUnsaved;

    public Game Game { get; private set; } = null!;
    public FamilyClient Client { get; private set; } = null!;
    public Screen? Screen { get; private set; }
    public FamilyStrings FamilyText { get; } = new();
    public AvatarFrameStrings FrameText { get; } = new();
    public PlayerSave Save => _host.Save;
    public bool IsWarningShown => _warning is not null;

    /// <summary>For the self-test, whose window may lose focus to anything else on the desktop.</summary>
    public bool IgnoresFocus { get; set; }

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        GetTree().QuitOnGoBack = false;
        Game = GetNode<Game>("Game");
        Game.SetRunning(false);
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _layer.AddChild(_root);
        AddChild(_layer);

        // Development builds can use throwaway folders. Release builds must not offer a way around the family.
        var data = OS.GetUserDataDir();
        string? testFamily = null;
        if (OS.IsDebugBuild())
        {
            foreach (var arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith("--data="))
                    data = arg["--data=".Length..];
                if (arg.StartsWith("--family-store="))
                    testFamily = arg["--family-store=".Length..];
            }
            if (SelfTest.IsRequested)
                (data, testFamily) = SelfTest.Prepare();
        }

        var saves = new SaveStore(data);
        _host = new PlayerHost(saves) { Capture = save => Game.Capture(save) };
        _host.Closed += () =>
        {
            Game.SetRunning(false);
            _playing = false;
            _rewards.Clear();
            HideWarning();
        };
        _locator = FamilyPlatforms.CreateLocator(testFamily);
        Client = new FamilyClient(new FamilyClientOptions(GameId, Path.Combine(data, "family.json")), _locator, _host, new GodotDispatcher());
        _gate = new FamilyGate(Client, FamilyText, id => _host.Peek(id)?.EquippedFrame, OpenFamilyApp, Show);
        _menus = new Menus(this);

        Game.Hud.MenuPressed += OpenMenu;
        Game.Hud.SoundToggled += on => Change(s => s with { Sound = on });
        Game.Pointer.IsBlocked = at => Game.Hud.IsOverControl(at) || _warning?.GetGlobalRect().HasPoint(at) == true;
        Game.TrayCleared += (tray, seconds) =>
        {
            Reach(tray, save => Achievements.Clear(save, tray, seconds));
            _host.TrySave();
        };
        Game.AllPlacesFound += () => Reach(Achievements.Explorer, save => Achievements.Earn(save, Achievements.Explorer));
        GetViewport().SizeChanged += Fit;
        if (DisplayServer.IsDarkModeSupported())
            DisplayServer.SetSystemThemeChangeCallback(Callable.From(ApplySettings));

        Client.StateChanged += (_, _) => Callable.From(Update).CallDeferred();
        Client.TimeWarning += (_, e) => Callable.From(() => ShowWarning(e.Remaining)).CallDeferred();
        ApplySettings();
        Update();
        Track(Client.InitializeAsync());

        if (OS.IsDebugBuild() && SelfTest.IsRequested)
            AddChild(new SelfTest(this));
    }

    // ---- Session and screens ----

    private void Update()
    {
        if (OS.IsDebugBuild())
            GD.Print($"Family: {Client.State}, {Client.Mode}, {Time.GetTicksMsec()} ms after start"); // never who
        if (Client.State != FamilyClientState.Playing)
        {
            _shownSession = 0;
            _playing = false;
            Game.SetRunning(false);
            ApplySettings();
            Track(_gate.UpdateAsync());
            return;
        }
        if (_shownSession == Client.SessionNumber)
            return;
        _shownSession = Client.SessionNumber;
        _gate.Reset();
        Game.Load(Save);
        ApplySettings();
        _menus.Main();
    }

    public void Show(Screen screen)
    {
        CloseScreen();
        Screen = screen;
        _root.AddChild(screen);
        _root.MoveChild(screen, 0); // under the time warning
        Fit();
    }

    private void CloseScreen()
    {
        if (Screen is null)
            return;
        _root.RemoveChild(Screen);
        Screen.QueueFree();
        Screen = null;
    }

    public bool HasRound(string tray) => Save.Rounds.ContainsKey(tray);

    public void PlayTray(string tray)
    {
        if (Client.State != FamilyClientState.Playing)
            return;
        CloseScreen();
        _playing = true;
        if (Game.Tray != tray || !Game.Session.Started || Game.Session.IsCleared)
            Game.OpenTray(tray);
        Game.SetRunning(_foreground);
    }

    /// <summary>Leaves the tray without losing the round.</summary>
    public void OpenMenu()
    {
        if (Client.State != FamilyClientState.Playing)
            return;
        _playing = false;
        Game.SetRunning(false);
        _host.TrySave();
        if (_rewards.TryDequeue(out var award))
            _menus.Reward(award, OpenMenu);
        else
            _menus.Main();
    }

    public void SwitchPlayer() => Track(Client.SwitchPlayerAsync());

    public bool OpenFamilyApp() => FamilyPlatforms.OpenFamilyApp(_locator);

    // ---- The player's settings, achievements and frames ----

    public void Change(Func<PlayerSettings, PlayerSettings> change)
    {
        _host.Save = Save with { Settings = change(Save.Settings) };
        ApplySettings();
        _host.TrySave();
    }

    public void Equip(string? frame)
    {
        _host.Save = Achievements.Equip(Save, frame);
        _host.TrySave();
    }

    // The frame is offered on the way back to the menu, so that play is not interrupted.
    private void Reach(string achievement, Func<PlayerSave, PlayerSave> change)
    {
        var before = Save;
        _host.Save = change(before);
        if (before.Achievements.Contains(achievement))
            return;
        var award = Achievements.All.First(a => a.Id == achievement);
        Game.Hud.Guide.Say(Strings.Achieved(award.Name));
        _rewards.Enqueue(award);
    }

    private void ApplySettings()
    {
        var settings = Save.Settings;
        var dark = settings.Appearance == Appearance.Dark || (settings.Appearance == Appearance.System && DisplayServer.IsDarkMode());
        _root.Theme = Screen.MakeTheme(dark ? UiPalette.Dark : UiPalette.Light, settings.LargeText);
        Game.Apply(settings, settings.ReducedMotion || DisplayServer.AccessibilityShouldReduceAnimation() == 1, dark);
    }

    private void Fit()
    {
        Game.Hud.Fit();
        Screen?.Fit(Game.Hud.Safe);
        if (_warning is null)
            return;
        var area = Game.Hud.PlayArea;
        _warning.Position = area.Position + new Vector2(14, 0);
        _warning.Size = new Vector2(area.Size.X - 28, 0);
    }

    // ---- Low playtime: a notice that does not pause the game ----

    private void ShowWarning(TimeSpan remaining)
    {
        HideWarning();
        if (Client.State != FamilyClientState.Playing)
            return;
        var row = new HBoxContainer();
        var message = Screen.Text(FamilyStrings.Text(FamilyText.WarningFormat, FamilyText.Duration(remaining)), "");
        message.AutowrapMode = TextServer.AutowrapMode.Off;
        message.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        message.AccessibilityLive = AccessibilityServer.AccessibilityLiveMode.Polite;
        var dismiss = Screen.MakeButton(FamilyText.Dismiss, HideWarning, "");
        dismiss.CustomMinimumSize = new Vector2(130, Screen.TouchSize);
        dismiss.FocusMode = Control.FocusModeEnum.None; // it never takes focus
        row.AddChild(message);
        row.AddChild(dismiss);
        _warning = new PanelContainer { ThemeTypeVariation = "CardPanel" };
        _warning.AddChild(row);
        _root.AddChild(_warning);
        Fit();
    }

    public void HideWarning()
    {
        _warning?.QueueFree();
        _warning = null;
    }

    // ---- Lifecycle ----

    public override void _Notification(int what)
    {
        if (Client is null)
            return;
        // A visible but inactive window is not foreground play on a desktop.
        var mobile = OS.HasFeature("mobile");
        if (what == (mobile ? NotificationApplicationPaused : NotificationApplicationFocusOut) && !IgnoresFocus)
            SetForeground(false);
        else if (what == (mobile ? NotificationApplicationResumed : NotificationApplicationFocusIn) && !IgnoresFocus)
            SetForeground(true);
        else if (what == NotificationWMCloseRequest)
            Close();
        else if (what == NotificationWMGoBackRequest)
            GoBack();
    }

    public void SetForeground(bool foreground)
    {
        _foreground = foreground;
        // Time is not counted in the background, so nothing may be played there either.
        if (_playing)
        {
            Game.SetRunning(false);
            Game.Hud.Visible = true;
        }
        Track(foreground ? ReturnAsync() : Client.OnBackgroundAsync());
    }

    private async Task ReturnAsync()
    {
        await Client.OnForegroundAsync();
        if (_playing && _foreground && Client.State == FamilyClientState.Playing)
            Game.SetRunning(true);
    }

    public override void _UnhandledKeyInput(InputEvent e)
    {
        if (!e.IsActionPressed("ui_cancel"))
            return;
        GetViewport().SetInputAsHandled();
        if (_playing || Screen?.Back is not null)
            GoBack();
    }

    private void GoBack()
    {
        if (_playing)
            OpenMenu();
        else if (Screen?.Back is { } back)
            back();
        else
            Close();
    }

    private async void Close()
    {
        if (_closing)
            return;
        _closing = true;
        try
        {
            await Client.OnBackgroundAsync();
            if ((_host.HasUnsavedProgress || Client.State == FamilyClientState.SaveFailed) && !_warnedUnsaved)
            {
                _warnedUnsaved = true;
                _closing = false;
                OS.Alert(Strings.NotSaved, Strings.Title);
                await Client.OnForegroundAsync();
                return;
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
        }
        GetTree().Quit();
    }

    private static async void Track(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
        {
            // The app is shutting down.
        }
    }
}
