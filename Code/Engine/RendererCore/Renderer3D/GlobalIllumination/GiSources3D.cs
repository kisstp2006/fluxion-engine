// SPDX-License-Identifier: MIT OR Apache-2.0
using Fluxion.Rhi;

namespace Fluxion.Renderer3D;

/// <summary>What the screen's passes read and mark of the light from everywhere, as one renderer's graph knows it: the atlas, the
/// distance fields and what is in them, the probes' marks, what glows, and the sky's atlas.</summary>
internal sealed class GiSources3D
{
    public required GraphResource Atlas { get; init; }
    public required GraphResource SkyAtlas { get; init; }
    public required GraphResource Instances { get; init; }
    public required GraphResource MeshFields { get; init; }
    public required GraphResource Materials { get; init; }
    public required GraphResource MeshSurfaces { get; init; }
    public required GraphResource ReadMarks { get; init; }
    public required GraphResource Glows { get; init; }
    public required GraphResource GlowLight { get; init; }
    public GraphResource[] Distances { get; } = new GraphResource[DistanceFields3D.Cascades];
    public GraphResource[] Owners { get; } = new GraphResource[DistanceFields3D.Cascades];

    /// <summary>As the graph that brings them up to date has them.</summary>
    public static GiSources3D Of(DistanceFields3D fields, ProbeGi3D probes, GraphResource atlas, GraphResource skyAtlas)
    {
        var sources = new GiSources3D
        {
            Atlas = atlas, SkyAtlas = skyAtlas, Instances = fields.InstancesResource, MeshFields = fields.MeshFieldsResource, Materials = fields.MaterialsResource,
            MeshSurfaces = fields.MeshSurfacesResource, ReadMarks = probes.ReadResource, Glows = probes.GlowsResource, GlowLight = probes.GlowLightResource,
        };
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
            (sources.Distances[cascade], sources.Owners[cascade]) = (fields.DistancesResource(cascade), fields.OwnersResource(cascade));
        return sources;
    }

    /// <summary>Those of <paramref name="gi"/> imported into another renderer's <paramref name="graph"/>.</summary>
    public static GiSources3D Import(RenderGraph graph, GiRenderer3D gi, GraphResource skyAtlas)
    {
        var (fields, probes) = (gi.Fields, gi.Probes);
        var sources = new GiSources3D
        {
            SkyAtlas = skyAtlas,
            Atlas = graph.Import(gi.Atlas, "GI atlas", storage: true),
            Instances = graph.Import(fields.Instances.Buffer, "field instances"),
            MeshFields = graph.Import(fields.MeshFields.Buffer, "mesh fields"),
            Materials = graph.Import(fields.Materials.Buffer, "mesh fields' materials"),
            MeshSurfaces = graph.Import(fields.MeshSurfaces, "mesh field surfaces"),
            ReadMarks = graph.Import(probes.ReadMarks, "probes read in the open"),
            Glows = graph.Import(fields.Glows.Parts.Buffer, "glows"),
            GlowLight = graph.Import(probes.GlowLight, "glows' light"),
        };
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            sources.Distances[cascade] = graph.Import(fields.Distances[cascade], $"distance field {cascade}", storage: true);
            sources.Owners[cascade] = graph.Import(fields.Owners[cascade], $"distance field owners {cascade}", storage: true);
        }
        return sources;
    }

    /// <summary>What <paramref name="gi"/> made again since, put in <paramref name="graph"/> in place of the old.</summary>
    public void Reimport(RenderGraph graph, GiRenderer3D gi)
    {
        graph.Replace(Atlas, gi.Atlas);
        graph.Replace(Instances, gi.Fields.Instances.Buffer);
        graph.Replace(MeshFields, gi.Fields.MeshFields.Buffer);
        graph.Replace(Materials, gi.Fields.Materials.Buffer);
        graph.Replace(MeshSurfaces, gi.Fields.MeshSurfaces);
        graph.Replace(Glows, gi.Fields.Glows.Parts.Buffer);
        for (var cascade = 0; cascade < DistanceFields3D.Cascades; cascade++)
        {
            graph.Replace(Distances[cascade], gi.Fields.Distances[cascade]);
            graph.Replace(Owners[cascade], gi.Fields.Owners[cascade]);
        }
    }
}
