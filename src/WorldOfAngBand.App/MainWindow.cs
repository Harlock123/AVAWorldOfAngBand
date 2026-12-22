using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using SkiaSharp;
using WorldOfAngBand.App.Rendering;
using WorldOfAngBand.App.Services;
using WorldOfAngBand.App.Windows;
using WorldOfAngBand.Audio;
using WorldOfAngBand.Engine.Geometry;
using WorldOfAngBand.Game;

namespace WorldOfAngBand.App;

/// <summary>How the map is drawn: AshenReliquary's isometric art, or AVABand's classic letters or tiles from above.</summary>
public enum ViewMode
{
    Isometric,
    Letters,
    Tiles,
}

/// <summary>
/// The game window: the view, and the keys and clicks that move the hero. In the isometric view keys move the hero the
/// way they point on screen (up is up the screen), since the map is turned forty-five degrees; in the classic views up
/// is north, as in Angband. A journey or a rest stops when a monster comes into view or the hero is hurt.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly Queue<Direction> _travel = new();
    private readonly DispatcherTimer _frames;
    private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
    private readonly Graveyard _graveyard;
    private bool _resting;

    public MainWindow(DungeonSession session, Graveyard? graveyard = null)
    {
        Icon = AppIcon.Window;
        Title = "AVAWorldOfAngBand";
        Width = 1280;
        Height = 800;
        MinWidth = 640;
        MinHeight = 400;
        Background = new SolidColorBrush(Color.FromRgb(9, 8, 13));
        _graveyard = graveyard ?? Graveyard.Default;
        State = new ViewState(() => _clock.Elapsed.TotalSeconds);
        Hud = new HudPainter();
        View = new IsoView(State, Hud);
        Classic = new ClassicView(State, Hud, View.Gate);
        State.Happened += OnHappened;
        Start(session);
        Mode = ViewMode.Isometric;

        KeyDown += (_, e) => e.Handled = Press(e.Key, e.KeyModifiers);
        TextInput += (_, e) => e.Handled = Type(e.Text);
        foreach (var view in new Control[] { View, Classic })
        {
            view.PointerPressed += (_, e) =>
            {
                if (e.GetCurrentPoint(view).Properties.IsLeftButtonPressed)
                    Click(MapAt(e.GetPosition(view)));
            };
            view.PointerMoved += (_, e) => Point(e.GetPosition(view));
            view.PointerExited += (_, _) => Hud.Hover = null;
        }
        View.PointerWheelChanged += (_, e) => View.ZoomLevel += Math.Sign(e.Delta.Y);
        // The torches flicker and everyone breathes, so the view is redrawn every frame; a journey or a rest takes a step
        // whenever the last one has been drawn.
        _frames = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, (_, _) => Tick());
        _frames.Start();
        Closed += (_, _) =>
        {
            _frames.Stop();
            Sound.Dispose();
        };
    }

    public ViewState State { get; }

    public HudPainter Hud { get; }

    public IsoView View { get; }

    public ClassicView Classic { get; }

    public DungeonSession Session { get; private set; } = null!;

    /// <summary>Squares still to walk on the current journey.</summary>
    public int StepsLeft => _travel.Count;

    public bool Resting => _resting;

    public ViewMode Mode
    {
        get => field;
        set
        {
            field = value;
            Classic.Tiles = value == ViewMode.Tiles;
            Sound.Isometric = value == ViewMode.Isometric;
            Content = value == ViewMode.Isometric ? View : Classic;
            Hud.KeysLine = value == ViewMode.Isometric
                ? "Arrows/keypad: walk · 1–0: abilities · < >: stairs · g: pick up · i: pack · f: feats · J: journal · R: rest · q: flask · click: travel · wheel: zoom · Ctrl+T: classic view · Ctrl+O: sound · Ctrl+Q: quit"
                : "Arrows/keypad: walk (up is north) · 1–0: abilities · < >: stairs · g: pick up · i: pack · f: feats · J: journal · R: rest · q: flask · click: travel · Ctrl+T: next view · Ctrl+O: sound · Ctrl+Q: quit";
            Redraw();
        }
    }

    private void Start(DungeonSession session)
    {
        _travel.Clear();
        _resting = false;
        Session = session;
        Hud.Book = [];
        State.Session = session;
    }

    /// <summary>A new Lantern-sworn: a new seed, the same game data, the hero as born (or the last one's birth again).</summary>
    public void NewGame(ulong? seed = null, Birth? birth = null)
    {
        _lastBirth = birth ?? _lastBirth;
        Start(new DungeonSession(Session.Data, seed ?? (ulong)Environment.TickCount64, Session.Content, Session.Bridge, birth: _lastBirth));
    }

    private Birth? _lastBirth;

    /// <summary>What plays (the spec's section 8.1): silent until the app gives it OpenAL and the sound pack.</summary>
    public SoundDirector Sound
    {
        get => field;
        set
        {
            field = value;
            value.Isometric = Mode == ViewMode.Isometric;
            if (value.Engine is NullAudioEngine { Reason: { } reason })
                State.Note(reason);
        }
    } = new(new NullAudioEngine(), SoundPack.None);

    /// <summary>What the music follows: the birth window and the book of the dead have the title's, the epilogue its own.</summary>
    public SoundScreen Screen =>
        _birthOpen || Session.IsOver ? SoundScreen.Title
        : Session.Won && State.ShowEpilogue ? SoundScreen.Epilogue
        : SoundScreen.Game;

    private bool _birthOpen;

    /// <summary>The Sound window (Ctrl+O): volumes, switches and the mixing period, kept in settings.json.</summary>
    public SoundWindow OpenSound()
    {
        var window = new SoundWindow(Sound, Settings, SettingsPath);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>Ctrl+M: everything silent, or back as it was.</summary>
    public void ToggleMute()
    {
        Settings.Sound = Settings.Sound with { Muted = !Settings.Sound.Muted };
        Sound.Apply(Settings.Sound);
        Settings.Save(SettingsPath);
        State.Note(Settings.Sound.Muted ? "Sound off (Ctrl+M to turn it on)." : "Sound on.");
    }

    /// <summary>The player's settings (the mods switched off).</summary>
    public AppSettings Settings { get; set; } = new();

    /// <summary>How each mod fared when the game's data was loaded.</summary>
    public IReadOnlyList<Data.ModLoadResult> ModsLoaded { get; set; } = [];

    /// <summary>Where the mods are, and where the settings are kept (tests point them elsewhere).</summary>
    public string ModsRoot { get; set; } = Data.DataLoader.UserModsRoot;

    public string? SettingsPath { get; set; }

    /// <summary>The mods: what each adds, and a switch to leave it out next time.</summary>
    public ModsWindow OpenMods()
    {
        var window = new ModsWindow(ModsRoot, Settings, ModsLoaded, SettingsPath);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>The daily and weekly boards (tests point it elsewhere).</summary>
    public ChallengeBoard Challenges { get; set; } = new(ChallengeBoard.DefaultPath);

    /// <summary>Today's dungeon and this week's challenge: the chosen one begins at once.</summary>
    public ChallengeWindow OpenChallenges(DateOnly? day = null)
    {
        var name = _lastBirth?.Character?.Name ?? Session.Hero.Name;
        var window = new ChallengeWindow(Session.Content, Challenges, name, day ?? Game.Challenges.Today(), (seed, birth) => NewGame(seed, birth));
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>Where AVAAshenReliquary's saves are read from for a Legacy; null for its own folder.</summary>
    public string? LegacyFolder { get; set; }

    /// <summary>
    /// The birth window: a new hero, begun when the player goes down (on the seed given, or a new one). Closed without
    /// choosing, the game goes on as it was.
    /// </summary>
    public BirthWindow OpenBirth(ulong? seed = null)
    {
        var window = new BirthWindow(Session.Content, AshenLegacy.Read(LegacyFolder), _lastBirth);
        _birthOpen = true;
        window.Closed += (_, _) => _birthOpen = false;
        window.Chosen += birth => NewGame(seed, birth);
        window.ChallengesWanted += () => OpenChallenges();
        window.ModsWanted += () => OpenMods();
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    private void OnHappened(IGameEvent e)
    {
        switch (e)
        {
            case MonsterAppearedEvent:
            case StrikeEvent { ByHero: false }:
                Stop();
                break;
            case HeroDiedEvent died:
                Stop();
                Hud.Book = _graveyard.Add(died.Record);
                if (Session.Birth.Challenge is not null)
                    Challenges.Record(Session);
                break;
            case StoryChoiceEvent story:
                Stop();
                Dispatcher.UIThread.Post(() => OpenStory(story));
                break;
            case ShrineEvent shrine:
                Stop();
                Dispatcher.UIThread.Post(() => OpenShrine(shrine));
                break;
            case ReadingEvent reading:
                Stop();
                Dispatcher.UIThread.Post(() => OpenReading(reading));
                break;
            case RiftEvent rift:
                Stop();
                Dispatcher.UIThread.Post(() => OpenRift(rift));
                break;
            case LevelUpEvent when Session.Hero.Character.PendingLevels.Count > 0 && ShowDialogs:
                Stop();
                Dispatcher.UIThread.Post(() => OpenLevelUp());
                break;
            case HeroWonEvent:
                Stop();
                State.ShowEpilogue = true;
                break;
            case ShopEnteredEvent shop:
                Stop();
                // Once the step is done: the shop's window.
                Dispatcher.UIThread.Post(() => OpenStore(shop.StoreId));
                break;
        }
    }

    private void Stop()
    {
        _travel.Clear();
        _resting = false;
    }

    /// <summary>The map direction a key moves the hero in the isometric view, by where it points on screen; null for other keys.</summary>
    public static Direction? DirectionFor(Key key) => key switch
    {
        Key.Up or Key.NumPad8 or Key.K => Direction.NorthWest,
        Key.PageUp or Key.NumPad9 or Key.U => Direction.North,
        Key.Right or Key.NumPad6 or Key.L => Direction.NorthEast,
        Key.PageDown or Key.NumPad3 or Key.N => Direction.East,
        Key.Down or Key.NumPad2 or Key.J => Direction.SouthEast,
        Key.End or Key.NumPad1 or Key.B => Direction.South,
        Key.Left or Key.NumPad4 or Key.H => Direction.SouthWest,
        Key.Home or Key.NumPad7 or Key.Y => Direction.West,
        _ => null,
    };

    /// <summary>The map direction a key moves the hero in the classic views: as on Angband's keypad, up is north.</summary>
    public static Direction? ClassicDirectionFor(Key key) => key switch
    {
        Key.Up or Key.NumPad8 or Key.K => Direction.North,
        Key.PageUp or Key.NumPad9 or Key.U => Direction.NorthEast,
        Key.Right or Key.NumPad6 or Key.L => Direction.East,
        Key.PageDown or Key.NumPad3 or Key.N => Direction.SouthEast,
        Key.Down or Key.NumPad2 or Key.J => Direction.South,
        Key.End or Key.NumPad1 or Key.B => Direction.SouthWest,
        Key.Left or Key.NumPad4 or Key.H => Direction.West,
        Key.Home or Key.NumPad7 or Key.Y => Direction.NorthWest,
        _ => null,
    };

    /// <summary>A key pressed: true when the game used it.</summary>
    public bool Press(Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        if (modifiers.HasFlag(KeyModifiers.Control))
        {
            switch (key)
            {
                case Key.T:
                    Mode = (ViewMode)(((int)Mode + 1) % 3);
                    return true;
                case Key.Q:
                    Stop();
                    OpenQuit();
                    return true;
                case Key.O:
                    Stop();
                    OpenSound();
                    return true;
                case Key.M:
                    ToggleMute();
                    return true;
                default:
                    return false;
            }
        }
        if (Session.IsOver)
        {
            if (key is Key.Enter or Key.Return)
            {
                if (ShowDialogs)
                    OpenBirth();
                else
                    NewGame();
            }
            return true;
        }
        if (Session.Won && State.ShowEpilogue)
        {
            if (key is Key.Enter or Key.Return)
                Retire();
            else if (key == Key.Escape)
                State.ShowEpilogue = false;
            return true;
        }
        var direction = Mode == ViewMode.Isometric ? DirectionFor(key) : ClassicDirectionFor(key);
        if (direction is { } d)
        {
            Stop();
            Do(new Walk(d));
            return true;
        }
        if (key is >= Key.D0 and <= Key.D9)
            return UseAbility(key == Key.D0 ? 9 : key - Key.D1);
        switch (key)
        {
            case Key.NumPad5 or Key.Clear:
                Stop();
                Do(new Hold());
                return true;
            case Key.Escape:
                Stop();
                return true;
        }
        return false;
    }

    /// <summary>Typed text: '&gt;' and '&lt;' take the stairs, as in Angband; ',' stays put; 'R' rests; 'q' drinks a flask.</summary>
    public bool Type(string? text)
    {
        if (Session.IsOver)
            return false;
        switch (text)
        {
            case ">":
                Stop();
                Do(new TakeStairs(Down: true));
                return true;
            case "<":
                Stop();
                Do(new TakeStairs(Down: false));
                return true;
            case ",":
                Stop();
                Do(new Hold());
                return true;
            case "q":
                Stop();
                Do(new QuaffFlask());
                return true;
            case "R":
                return StartResting();
            case "g":
                Stop();
                Do(new PickUp());
                return true;
            case "i":
                Stop();
                OpenInventory();
                return true;
            case "f":
                Stop();
                OpenLevelUp();
                return true;
            case "J":
                Stop();
                OpenJournal();
                return true;
        }
        return false;
    }

    /// <summary>
    /// Uses the ability in a bar slot (0 for key 1): on the monster under the pointer, or else the nearest one in sight.
    /// </summary>
    public bool UseAbility(int index)
    {
        var bar = Session.Powers.Bar;
        if (index < 0 || index >= bar.Count)
            return false;
        Stop();
        Do(new UsePower(bar[index].Id, _pointed is { } at && Session.FoeAt(at) is { } foe && Session.Seen(foe) ? at : null));
        return true;
    }

    /// <summary>Leaving the game (Ctrl+Q), asked first: confirmed, the window closes.</summary>
    public QuitWindow OpenQuit()
    {
        var window = new QuitWindow(!Session.IsOver, Close);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>The square under the pointer, when a monster stands there.</summary>
    private Loc? _pointed;

    /// <summary>The level-up window, for the picks a new level brings (feats, a skill increase).</summary>
    public LevelUpWindow? OpenLevelUp()
    {
        if (Session.Hero.Character.PendingLevels.Count == 0)
            return null;
        var window = new LevelUpWindow(Session, Do);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>Whether a dialog (the pack, a shop) is open: tests open them without showing them.</summary>
    public bool ShowDialogs { get; set; } = true;

    /// <summary>The pack's window: wield, use, take off or drop.</summary>
    public InventoryWindow OpenInventory()
    {
        var window = new InventoryWindow(Session, Do);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>Something read in the province.</summary>
    public ReadingWindow OpenReading(ReadingEvent reading)
    {
        var window = new ReadingWindow(reading.Title, [(reading.Title, reading.Where, reading.Text)]);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>The journal (J): everything read and kept in the province.</summary>
    public ReadingWindow OpenJournal()
    {
        var window = new ReadingWindow("Journal", Session.Journal.Select(e => (e.Title, e.Where, e.Text)).ToList());
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>A Lantern Rift.</summary>
    public RiftWindow OpenRift(RiftEvent rift)
    {
        var window = new RiftWindow(rift, Do);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>A shrine in the province.</summary>
    public ShrineWindow OpenShrine(ShrineEvent shrine)
    {
        var window = new ShrineWindow(shrine, Do);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>A story level's altar.</summary>
    public StoryWindow OpenStory(StoryChoiceEvent story)
    {
        var window = new StoryWindow(story, Do);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>
    /// The winner lays down the lantern: their line goes into the Order's book (not struck through), and the next
    /// Lantern-sworn starts.
    /// </summary>
    public void Retire()
    {
        Hud.Book = _graveyard.Add(Session.Retire());
        if (Session.Birth.Challenge is not null)
            Challenges.Record(Session);
        NewGame();
        if (ShowDialogs)
            OpenBirth();
    }

    /// <summary>A shop's window.</summary>
    public StoreWindow OpenStore(string id)
    {
        var window = new StoreWindow(Session, Session.Stores[id], View.Gate);
        if (ShowDialogs)
            _ = window.ShowDialog(this);
        return window;
    }

    /// <summary>Rests until healed, or until a monster turns up (Angband's R&amp;).</summary>
    public bool StartResting()
    {
        Stop();
        string? why;
        lock (View.Gate)
            why = Session.CannotRest();
        if (why is not null)
        {
            Do(new Rest());
            return true;
        }
        _resting = true;
        return true;
    }

    private Loc MapAt(Point p) => Mode == ViewMode.Isometric ? View.ToMap(p) : Classic.ToMap(p);

    /// <summary>A click: on a monster beside the hero, strike it; anywhere known, travel there.</summary>
    public void Click(Loc target)
    {
        if (Session.IsOver)
            return;
        var hero = Session.Hero.Position;
        if (target.ChebyshevTo(hero) == 1 && Session.FoeAt(target) is { } foe && Session.Seen(foe))
        {
            Stop();
            Do(new Walk(DirectionExtensions.FromOffset(target.X - hero.X, target.Y - hero.Y)));
            return;
        }
        TravelTo(target);
    }

    /// <summary>The pointer moved: name the monster under it, with its numbers.</summary>
    private void Point(Point p)
    {
        lock (View.Gate)
        {
            var at = MapAt(p);
            _pointed = Session.FoeAt(at) is { } pointed && Session.Seen(pointed) ? at : null;
            Hud.Hover = Session.FoeAt(at) is { } foe && Session.Seen(foe)
                ? (new SKPoint((float)p.X, (float)p.Y),
                    $"{foe.Name}  ·  level {foe.Level}, AC {foe.ArmorClass().Total}, {Math.Max(0, foe.Monster.Hp)}/{foe.Monster.MaxHp} HP"
                    + (foe.Monster.IsAsleep ? ", asleep" : foe.Monster.IsAfraid ? ", afraid" : ""))
                : Session.Level.InBounds(at) && Session.Known.IsKnown(at) && Session.Known.RememberedObject(at) is { } item
                    ? (new SKPoint((float)p.X, (float)p.Y), Session.NameOf(item))
                    : null;
        }
    }

    /// <summary>Sets off for a square the hero knows, a step each time the last one has been drawn.</summary>
    public bool TravelTo(Loc target)
    {
        Stop();
        IReadOnlyList<Direction>? path;
        lock (View.Gate)
            path = Session.PathTo(target);
        if (path is null)
            return false;
        foreach (var step in path)
            _travel.Enqueue(step);
        return true;
    }

    /// <summary>One frame: the next step of a journey or a rest, if the last has been drawn, and a redraw.</summary>
    public void Tick()
    {
        Sound.Update(Session, Screen);
        if (!State.Sliding && !Session.IsOver)
        {
            if (_travel.Count > 0)
            {
                var step = _travel.Dequeue();
                var at = Session.Hero.Position;
                Do(new Walk(step));
                // A door on the way opens and the step is tried again; anything else that stops the hero ends the journey.
                if (Session.Hero.Position == at)
                {
                    var door = at.Step(step);
                    if (Session.Level.InBounds(door) && Session.Level.IsDoor(door) && Session.Level.IsPassable(door) && Session.FoeAt(door) is null)
                        Do(new Walk(step));
                    if (Session.Hero.Position == at)
                        _travel.Clear();
                }
            }
            else if (_resting)
            {
                // Several turns of rest a frame: a full rest takes a few seconds, not a minute.
                for (var i = 0; i < 4 && _resting; i++)
                {
                    bool can;
                    lock (View.Gate)
                        can = Session.CannotRest() is null;
                    if (!can || !Do(new Rest()))
                        _resting = false;
                }
            }
        }
        Redraw();
    }

    private void Redraw()
    {
        if (Mode == ViewMode.Isometric)
            View.InvalidateVisual();
        else
            Classic.InvalidateVisual();
    }

    private bool Do(GameCommand command)
    {
        lock (View.Gate)
            return Session.Perform(command);
    }
}
