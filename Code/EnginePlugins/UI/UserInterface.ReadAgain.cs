// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Text.Json;
using Fluxion.Core.Files;
using Fluxion.Core.Resources;

namespace Fluxion.Plugins.UI;

// Themes whose files changed.
public sealed partial class UserInterface : IReloader
{
    private string FileOf(string name) => InterfaceAssets.FileOf(_application.Files, name);

    IEnumerable<string> IReloader.Files
    {
        get
        {
            var names = _themes.Values.SelectMany(themes => themes.Files);
            return (_themePath.Length > 0 ? names.Append(_themePath) : names).Select(FileOf);
        }
    }

    ReloadWork? IReloader.Reload(string path) => ((IReloader)this).Files.Contains(path) ? new ReloadedTheme(this, path) : null;

    private sealed class ReloadedTheme(UserInterface owner, string path) : ReloadWork
    {
        private byte[] _file = [];

        public override void Read()
        {
            _file = owner._application.Files.ReadBytes(path);
            using var whole = JsonDocument.Parse(_file, HandWrittenJson.Document);
        }

        public override bool Take(long until)
        {
            if (owner.FileOf(owner._themePath) == path && !SceneThemes.IsSceneTheme(_file) && owner.Ui.ApplyTheme(_file, out var problem) != 0) throw new InvalidDataException(problem);
            foreach (var themes in owner._themes.Values) themes.Forget(path);
            return true;
        }
    }
}
