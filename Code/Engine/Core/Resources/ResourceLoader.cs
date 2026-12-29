// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Diagnostics.Contracts;
using System.Text;
using Fluxion.Core.Scripting;

namespace Fluxion.Core.Resources;

/// <summary>What makes a <typeparamref name="T"/> from its file; derive from
/// <see cref="ResourceLoader{T, TDecoded}"/>.</summary>
public abstract class ResourceLoader<T> where T : class
{
    private protected ResourceLoader() { }

    /// <summary>The endings of the files it reads, <c>.png</c>: what an asset list offers for a <typeparamref name="T"/>.
    /// None for what is made in code or with something else.</summary>
    public virtual IReadOnlyList<string> Endings => [];

    /// <summary>Whether what it made of a file is made again when the file changes (<see cref="ResourceManager.Reload"/>):
    /// <paramref name="part"/> is what its name has after the file's and a <c>#</c>, "" for the file's own. Only a loader whose
    /// resources nothing holds but by their handles says so.</summary>
    public virtual bool Reloads(string part) => false;

    /// <summary>The file whose bytes the resource named <paramref name="name"/> is made of, where the name has a part that
    /// <see cref="Reloads"/> knows, or none.</summary>
    public virtual string FileOf(string name) => Assets.AssetDatabase.FileOf(name);

    /// <summary>On the game's thread, before the file at <paramref name="path"/> is read again: forgets what was kept of it.</summary>
    public virtual void Reloading(string path) { }

    /// <summary>Some of what <paramref name="made"/> needs before it is shown in place of <paramref name="before"/>, as its
    /// texels on the graphics card, on the game's thread until <paramref name="until"/> (<see cref="System.Diagnostics.Stopwatch"/>);
    /// true once it is ready. Asked again the next frame until then.</summary>
    public virtual bool MakeReady(T made, T before, long until) => true;

    /// <summary>On a loading thread, after code has made <paramref name="made"/> there (<see cref="ResourceManager.MakeAsync"/>): does what the frame
    /// that uses it first would else be held up by.</summary>
    public virtual void Prepare(T made) { }

    /// <summary>The other files <paramref name="resource"/> is made of, as those it goes on from: it is read again when one of them
    /// changes. By their paths; one that is not there yet by its id.</summary>
    public virtual IReadOnlyList<string> MadeOf(T resource) => [];

    /// <summary>What is kept of a resource and the same made again, once it is ready: <paramref name="made"/>, or
    /// <paramref name="before"/> that took over all of the other, where more than handles hold on to it. The other is released.</summary>
    public virtual T Exchange(T made, T before) => made;

    /// <summary>On the game's thread, once <paramref name="now"/> has the place of <paramref name="before"/> under its handle, as a file read again or another
    /// resource added by the same name: for those who hold more than the handle, as a player does the place of the clip it plays. The other is released
    /// after it.</summary>
    public virtual void Exchanged(T now, T before) { }

    internal abstract object DecodeFile(byte[] bytes, string path);
    internal abstract T CreateFrom(object decoded, string path);

    /// <summary>Gives back what a resource holds when the last of its users lets it go: disposed, when it can be.</summary>
    public virtual void Release(T resource) => (resource as IDisposable)?.Dispose();
}

/// <summary>Makes a <typeparamref name="T"/> from its file in two halves: <see cref="Decode"/> on a loading thread,
/// touching nothing but the bytes, and <see cref="Create"/> on the game's thread, where the GPU, the mixer and the
/// world are. A loader with nothing for the game's thread decodes the resource itself and returns it from
/// <see cref="Create"/>.</summary>
public abstract class ResourceLoader<T, TDecoded> : ResourceLoader<T> where T : class where TDecoded : notnull
{
    /// <summary>On any thread, at the same time as other loads: throw to fail the load, saying why.</summary>
    protected abstract TDecoded Decode(byte[] bytes, string path);

    /// <summary>On the game's thread, in the frame the decoding is taken up.</summary>
    protected abstract T Create(TDecoded decoded, string path);

    internal sealed override object DecodeFile(byte[] bytes, string path) => Decode(bytes, path);
    internal sealed override T CreateFrom(object decoded, string path) => Create((TDecoded)decoded, path);
}

/// <summary>A file's text, UTF-8: dialogue, data a game reads its own way.</summary>
public sealed class TextResource(string text)
{
    public string Text { get; } = text;
}

/// <summary>Text files as scripts of other languages load them, <c>Texts.Load</c> and so on, and read them.</summary>
[ScriptApi(Name = "Texts"), GraphNode("", "Text", Icon = "document")]
public static class ScriptTexts
{
    /// <summary>A file's text, read now.</summary>
    [GraphNode("Load a text file", Words = "read open")]
    public static Handle<TextResource> Load(string path) => Resources.Load<TextResource>(path);

    /// <summary>Read on a loading thread: <see cref="State"/> says when it is ready.</summary>
    [GraphNode("Load a text file beside the game", Words = "read open async background")]
    public static Handle<TextResource> LoadAsync(string path) => Resources.LoadAsync<TextResource>(path);

    [Pure, GraphNode("Is a text file loaded", Words = "state ready")]
    public static ResourceState State(Handle<TextResource> text) => Resources.StateOf(text);

    /// <summary>The text, or none before it is ready.</summary>
    [Pure, GraphNode("Text of a file", Words = "read content")]
    public static string Read(Handle<TextResource> text) => Resources.Get(text)?.Text ?? "";

    /// <summary>Lets it go: the last who loaded it frees it.</summary>
    [GraphNode("Let a text file go", Words = "release free")]
    public static void Release(Handle<TextResource> text) => Resources.Release(text);

    private static ResourceManager Resources => ApiCall.Current<ResourceManager>();
}

/// <summary>A file's bytes, as they are.</summary>
public sealed class BytesResource(byte[] bytes)
{
    public ReadOnlyMemory<byte> Bytes { get; } = bytes;
}

internal sealed class TextLoader : ResourceLoader<TextResource, TextResource>
{
    public override IReadOnlyList<string> Endings => [".txt", ".json", ".csv", ".xml", ".md"];
    public override bool Reloads(string part) => part.Length == 0;

    protected override TextResource Decode(byte[] bytes, string path) => new(Encoding.UTF8.GetString(bytes));
    protected override TextResource Create(TextResource decoded, string path) => decoded;
}

internal sealed class BytesLoader : ResourceLoader<BytesResource, BytesResource>
{
    public override bool Reloads(string part) => part.Length == 0;
    protected override BytesResource Decode(byte[] bytes, string path) => new(bytes);
    protected override BytesResource Create(BytesResource decoded, string path) => decoded;
}
