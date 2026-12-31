// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Core.Graphics;
using Fluxion.Core.Input;
using Fluxion.Core.Project;
using Fluxion.Core.Scenes;
using Fluxion.Core.Scripting;
using Fluxion.Core.Time;
using Fluxion.Core.World;

namespace Fluxion.Core.Application;

/// <summary>What a game is doing in its window: the world it runs, the camera it looks through and the actions its
/// player has. A game has one state at a time (a menu, a level) and <see cref="GameApplication.SetState"/> moves
/// between them. Override what is needed; each hook has a plain default.</summary>
public abstract class GameState : IDisposable, IScriptCurrent<GameState>
{
    [ThreadStatic] private static GameState? _running;
    private GameApplication? _application;
    private GameWorld? _world;
    private readonly List<SceneLoading> _loading = [];
    private readonly List<string> _loadedScenes = [];
    private string? _nextScene;

    /// <summary>The scenes read into the state's world so far, each once, as they were asked for.</summary>
    public IReadOnlyList<string> LoadedScenes => _loadedScenes;

    /// <summary>The state updating on this thread, if one is: where the scripting API's scene calls go.</summary>
    public static GameState? Running => _running;

    static GameState IScriptCurrent<GameState>.Current => _running ?? NotUpdating();

    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static GameState NotUpdating() => throw new InvalidOperationException("the scripting API reaches the state only while it updates");

    /// <summary>The state's world; null before it starts and once it is left.</summary>
    public GameWorld? WorldIfActive => _world;
    public GameApplication Application => _application ?? Inactive<GameApplication>();
    public GameWorld World => _world ?? Inactive<GameWorld>();

    // The throw in a method of its own, so the getters are inlined.
    [System.Diagnostics.CodeAnalysis.DoesNotReturn]
    private static T Inactive<T>() => throw new InvalidOperationException("the state is not active");
    public Camera Camera { get; } = new();

    /// <summary>The actions the state's player has, over the project's and the built-in ones. Set into the input when the state
    /// starts.</summary>
    protected virtual IEnumerable<InputActionDefinition> InputActions => [];

    /// <summary>The world the state runs, made when it starts; it reads the application's input.</summary>
    protected virtual GameWorld CreateWorld()
    {
        var time = new FrameTime(Application.FixedFrameSeconds);
        Application.Settings<TimeSettings>().ApplyTo(time);
        return new GameWorld(time, Application.Input);
    }

    /// <summary>The world is made and the actions are set: add the modules, systems and entities.</summary>
    protected virtual void OnActivated() { }

    /// <summary>Reads a scene into the state's world, its resources loaded by the application: the roots it made.</summary>
    public IReadOnlyList<Entity> LoadScene(string path, Entity parent = default)
    {
        var roots = Scene.Load(World, Application.Files.ReadBytes(path), Scenes.SceneLoading.OptionsOf(Application.Files, Application.Resources, parent.IsNone ? default : parent.Id, Application.SceneReadiers), path);
        KeepLoaded(path);
        return roots;
    }

    private void KeepLoaded(string path)
    {
        if (!_loadedScenes.Contains(path)) _loadedScenes.Add(path);
    }

    /// <summary>Reads a scene and the files it names in the background, and then makes its entities in the state's world, a little a
    /// frame: for a loading screen, which goes on drawing. Nothing of the scene runs, is drawn or is found before all of it is there. A state
    /// left before that never opens it.
    /// <code>
    /// _loading = LoadSceneAsync("res://levels/one.scene");
    /// // each frame:
    /// bar.Value = _loading.Progress;
    /// if (_loading.Finished) bar.Visible = false;
    /// </code></summary>
    public SceneLoading LoadSceneAsync(string path, Entity parent = default)
    {
        var loading = new SceneLoading(World, Application.Files, Application.Resources, path, parent.IsNone ? default : parent.Id, Application.SceneReadiers);
        _loading.Add(loading);
        return loading;
    }

    /// <summary>Reads a scene into the state's world as <see cref="LoadScene"/> does, for scripts of other languages,
    /// which hold no list: its first root, or none for a scene with no entity.</summary>
    [ScriptApi, GraphNode("Load additional scene", "Scenes", Icon = "film", Words = "load open level part file")]
    public Entity LoadSceneRoot([AssetFilter(".scene", ".json")] string path, [GraphNode("Parent")] Entity parent = default)
    {
        var roots = LoadScene(path, parent);
        return roots.Count == 0 ? default : roots[0];
    }

    /// <summary>Puts an instance of a prefab, a scene of one root, or of a model into the state's world. It stays one: <see cref="SaveScene"/>
    /// writes only what is otherwise in it than in its file.
    /// <code>
    /// var enemy = state.Spawn("res://enemies/slime.json");
    /// enemy.Get&lt;Transform2D&gt;().Value.Position = door;
    /// </code></summary>
    [ScriptApi, GraphNode("Spawn object from prefab", "Scenes", Icon = "boxAdd", Words = "spawn create instance prefab scene model new", IsCommon = true)]
    public Entity Spawn([GraphNode("Prefab or model"), AssetFilter(".scene", ".json", ".glb", ".gltf", ".vrm")] string path, [GraphNode("Parent")] Entity parent = default) =>
        Scene.Spawn(World, path, Scenes.SceneLoading.OptionsOf(Application.Files, Application.Resources, parent.IsNone ? default : parent.Id, Application.SceneReadiers));

    /// <summary>Writes the state's world, or a branch of it, as a scene: where a game may write, as <c>user://garden.scene</c>.</summary>
    [ScriptApi, GraphNode("Save scene to file", "Scenes", Icon = "floppy", Words = "write scene keep level")]
    public void SaveScene([GraphNode("File")] string path, [GraphNode("Root object")] Entity root = default) =>
        Scene.Save(World, Application.Files, path, new SceneSaveOptions { Resources = Application.Resources, Root = root.IsNone ? default : root.Id });

    /// <summary>Goes to another scene before the next frame: everything goes but what no scene keeps (<see cref="Entity.IsSaved"/>), as a
    /// thing that plays the music, and the scene is read. Files that only the scene before used are let go of. The last one asked for in a frame counts;
    /// the one that is open begins anew.</summary>
    [ScriptApi, GraphNode("Change scene", "Scenes", Icon = "film", Words = "change load open level restart next again", IsCommon = true)]
    public void ChangeScene([AssetFilter(".scene", ".json"), GraphNode("Scene")] string path) => _nextScene = path;

    /// <summary>Ends the game after this frame.</summary>
    [ScriptApi, GraphNode("Quit game", "Scenes", Icon = "exitRight", Words = "quit exit close stop leave")]
    public void Quit() => Application.RequestQuit();

    private void OpenNextScene()
    {
        if (_nextScene is not { } path) return;
        _nextScene = null;
        var stay = new List<Entity>();
        foreach (var root in World.Roots)
            if (root.IsSaved) root.Despawn();
            else stay.Add(root);
        _loadedScenes.Clear();
        var unused = World.SceneResources.Leave(stay);
        try { LoadScene(path); }
        finally { unused.LetGo(); }
    }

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
        // The world survives a hot reload, but the application replaces its state.
        private readonly GameApplication _application;

        internal ProcessInputSystem(GameApplication application) => _application = application;

        protected override void Update() => _application.State?.ProcessInput();
    }

    internal void Activate(GameApplication application)
    {
        _application = application;
        application.Input.Actions.Reset([.. application.InputActions, .. InputActions]);
        _world = CreateWorld();
        _world.State = this;
        _world.AddSystem(new ProcessInputSystem(application));
        _world.AddSystem(new FixedTimers());
        _world.AddSystem(new FrameTimers());
        _world.AddSystem(new Fluxion.Renderer2D.SnapshotTransforms2D());
        _world.AddSystem(new Spatial.SnapshotTransforms3D());
        application.Plugins.AddSystemsTo(_world);
        OnActivated();
    }

    /// <summary>Whether its world is being updated, which it must outlive.</summary>
    internal bool Updating { get; private set; }

    internal void Update()
    {
        var outer = _running;
        _running = this;
        Updating = true;
        try
        {
            if (_loading.Count > 0) GoOnLoading();
            OpenNextScene();
            BeforeWorldUpdate();
            World.Step();
            AfterWorldUpdate();
        }
        finally
        {
            Updating = false;
            _running = outer;
        }
    }

    /// <summary>Goes on with the scenes on their way, and forgets those that are open.</summary>
    private void GoOnLoading()
    {
        var each = Application.SceneReadyingTime / _loading.Count;
        // One is gone where what another brought to life as it opened left the state.
        foreach (var scene in _loading.ToArray())
            if (_loading.Contains(scene) && scene.Continue(each))
            {
                _loading.Remove(scene);
                if (scene.Error is null) KeepLoaded(scene.Path);
            }
    }

    internal void Deactivate()
    {
        var outer = _running;
        _running = this;
        try
        {
            OnDeactivated();
        }
        finally
        {
            foreach (var scene in _loading) scene.LetGo();
            _loading.Clear();
            _loadedScenes.Clear();
            try
            {
                _world?.Dispose();
            }
            finally
            {
                _running = outer;
                _world = null;
                _application = null;
            }
        }
    }

    public virtual void Dispose() => GC.SuppressFinalize(this);
}
