namespace {{Namespace}};

/// <summary>Turns objects. Everything in this namespace belongs to the plugin and runs in a game whose <c>project.fluxion</c> lists <c>{{Namespace}}</c> among its plugins.</summary>
[Plugin({{TitleLiteral}}, Version = "1.0.0", MinimumEngine = "{{EngineVersion}}", Description = "Turns objects.")]
public sealed class {{Namespace}}Plugin : GamePlugin;
