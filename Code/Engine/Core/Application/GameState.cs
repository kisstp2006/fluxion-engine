// SPDX-License-Identifier: BSD-3-Clause
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Scenes;
using Fluxion.Core.Time;
using Fluxion.Core.World;

namespace Fluxion.Core.Application;

/// <summary>What a game is doing in its window: the world it runs, the camera it looks through and the actions its
/// player has. A game has one state at a time (a menu, a level) and <see cref="GameApplication.SetState"/> moves
/// between them. Override what is needed; each hook has a plain default.</summary>
public abstract class GameState : IDisposable
{
    private GameApplication? _application;
    private GameWorld? _world;

    internal GameWorld? WorldIfActive => _world;
    public GameApplication Application => _application ?? throw new InvalidOperationException("the state is not active");
    public GameWorld World => _world ?? throw new InvalidOperationException("the state is not active");
    public Camera Camera { get; } = new();

    /// <summary>The actions the state's player has, over the built-in ones. Set into the input when the state
    /// starts.</summary>
    protected virtual IEnumerable<InputActionDefinition> InputActions => [];

    /// <summary>The world the state runs, made when it starts; it reads the application's input.</summary>
    protected virtual GameWorld CreateWorld() => new(new FrameTime(Application.FixedFrameSeconds), Application.Input);

    /// <summary>The world is made and the actions are set: add the modules, systems and entities.</summary>
    protected virtual void OnActivated() { }

    /// <summary>Reads a scene into the state's world, its resources loaded by the application: the roots it made.</summary>
    public IReadOnlyList<Entity> LoadScene(string path, Entity parent = default) =>
        Scene.Load(World, Application.Files, path, Application.Resources, parent.IsNone ? default : parent.Id);

    /// <summary>Writes the state's world, or a branch of it, as a scene.</summary>
    public void SaveScene(string path, Entity root = default) =>
        Scene.Save(World, Application.Files, path, new SceneSaveOptions { Resources = Application.Resources, Root = root.IsNone ? default : root.Id });

    /// <summary>The last of the state, before its world goes.</summary>
    protected virtual void OnDeactivated() { }

    /// <summary>The game's code was reloaded, and the state, its world's scripts and systems made again in the newer
    /// code with their fields kept. <c>OnActivated</c> does not run again: a system the newer code adds is added
    /// here. The plugins' new systems are added already.</summary>
    protected virtual void OnReloaded() { }

    internal void RunReloaded() => OnReloaded();

    /// <summary>Reads the player each frame, in the world's input phase after the actions are worked out: what
    /// pauses a game or moves its camera.</summary>
    protected virtual void ProcessInput() { }

    protected virtual void BeforeWorldUpdate() { }
    protected virtual void AfterWorldUpdate() { }

    /// <summary>Calls <see cref="ProcessInput"/> first in the input phase, paused or not: what others order
    /// themselves by when they read the player after the state has.</summary>
    [RunIn(Phase.Input, Band = SystemBand.EngineFirst, Pause = PauseBehavior.Always)]
    public sealed class ProcessInputSystem : GameSystem
    {
        private readonly GameState _state;

        internal ProcessInputSystem(GameState state) => _state = state;

        protected override void Update() => _state.ProcessInput();
    }

    internal void Activate(GameApplication application)
    {
        _application = application;
        application.Input.Actions.Reset(InputActions);
        _world = CreateWorld();
        _world.AddSystem(new ProcessInputSystem(this));
        _world.AddSystem(new FixedTimers());
        _world.AddSystem(new FrameTimers());
        application.Plugins.AddSystemsTo(_world);
        OnActivated();
    }

    internal void Update()
    {
        BeforeWorldUpdate();
        World.Step();
        AfterWorldUpdate();
    }

    internal void Deactivate()
    {
        try
        {
            OnDeactivated();
        }
        finally
        {
            _world?.Dispose();
            _world = null;
            _application = null;
        }
    }

    public virtual void Dispose() => GC.SuppressFinalize(this);
}
