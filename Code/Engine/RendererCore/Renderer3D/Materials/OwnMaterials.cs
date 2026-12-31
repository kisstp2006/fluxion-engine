// SPDX-License-Identifier: MIT OR Apache-2.0
using System.Runtime.InteropServices;
using Fluxion.Core.Graphics;
using Fluxion.Ecs;

namespace Fluxion.Renderer3D;

/// <summary>The materials of things that have values of their own (<see cref="MaterialValues3D"/>): of each that such a thing wears a copy, with a row of its own among the
/// materials. So it is drawn together with all others, and is a material like any other for all that reads them.</summary>
internal sealed class OwnMaterials(MaterialTable materials)
{
    private sealed class Own
    {
        public required Material Material, From;
        public required int Row, FromRow;
        /// <summary>What <see cref="From"/> was like when it was copied.</summary>
        public int Revision;
        public MaterialValues3D Values;
        public bool IsWorn;
    }

    private readonly Dictionary<EntityId, List<Own>> _of = [];

    /// <summary>How many rows are taken for them.</summary>
    public int Count { get; private set; }

    /// <summary>The thing is asked for anew: what it does not wear any more is let go of by <see cref="End"/>.</summary>
    public void Begin(EntityId thing)
    {
        if (_of.TryGetValue(thing, out var worn))
            foreach (var own in worn) own.IsWorn = false;
    }

    /// <summary>The row of what a thing wears in place of a material, by that one's row.</summary>
    public int Of(EntityId thing, int row, in MaterialValues3D values)
    {
        if (!_of.TryGetValue(thing, out var worn)) _of[thing] = worn = [];
        var from = materials.At(row);
        var own = worn.Find(other => other.FromRow == row && ReferenceEquals(other.From, from));
        if (own is null)
        {
            var copy = from.Copy();
            worn.Add(own = new Own { Material = copy, From = from, FromRow = row, Row = materials.TakeRow(copy), Revision = from.Revision });
            Give(own, values);
            Count++;
        }
        else if (!Same(own.Values, values)) Give(own, values);
        own.IsWorn = true;
        return own.Row;
    }

    public void End(EntityId thing)
    {
        if (!_of.TryGetValue(thing, out var worn)) return;
        for (var at = worn.Count - 1; at >= 0; at--)
        {
            if (worn[at].IsWorn) continue;
            materials.GiveBackRow(worn[at].Row);
            worn.RemoveAt(at);
            Count--;
        }
        if (worn.Count == 0) _of.Remove(thing);
    }

    /// <summary>The thing is gone, or has no values of its own any more.</summary>
    public void LetGo(EntityId thing)
    {
        if (_of.Count == 0) return;
        Begin(thing);
        End(thing);
    }

    public void Clear()
    {
        foreach (var worn in _of.Values)
            foreach (var own in worn) materials.GiveBackRow(own.Row);
        _of.Clear();
        Count = 0;
    }

    /// <summary>What was copied and has changed since is copied again.</summary>
    public void Follow()
    {
        foreach (var worn in _of.Values)
            foreach (var own in worn)
            {
                if (own.Revision == own.From.Revision) continue;
                own.Material.Become(own.From);
                own.Revision = own.From.Revision;
                Give(own, own.Values);
            }
    }

    private static bool Same(in MaterialValues3D one, in MaterialValues3D other) =>
        MemoryMarshal.AsBytes(new ReadOnlySpan<MaterialValues3D>(in one)).SequenceEqual(MemoryMarshal.AsBytes(new ReadOnlySpan<MaterialValues3D>(in other)));

    /// <summary>Lays the values over the copy. All else of it is as it was copied.</summary>
    private static void Give(Own own, in MaterialValues3D values)
    {
        var (copy, from) = (own.Material, own.From);
        // What is not given any more is as the material has it.
        for (var at = 0; at < NamedValues.Most; at++)
        {
            var name = own.Values.Values[at].Name;
            if (name.IsNone || values.Values.Of(name) is not null) continue;
            if (from.SurfaceValues.TryGetValue(name.ToString(), out var kept)) copy.SurfaceValues[name.ToString()] = kept;
            else copy.SurfaceValues.Remove(name.ToString());
        }
        own.Values = values;
        var tint = values.Tint.LinearRgb;
        copy.Color = from.Color * new Vector4(tint, values.Tint.A);
        copy.Emission = from.Emission * MathF.Max(values.EmissionScale, 0) + values.EmissionColor.LinearRgb * MathF.Max(values.EmissionLuminance, 0);
        // The shaded side of a drawn surface has a colour of its own.
        if (from.Toon is { } toon) copy.Toon!.ShadeColor = toon.ShadeColor * tint;
        for (var at = 0; at < NamedValues.Most; at++)
            if (values.Values[at] is { Name.IsNone: false } given) copy.SurfaceValues[given.Name.ToString()] = given.Value;
        copy.Changed();
    }
}
