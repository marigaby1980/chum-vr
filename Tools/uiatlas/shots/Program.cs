using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using Chum.Core;
using Chum.Presentation;

// Usage: UiShots <ui_metrics.bytes> <output folder> [name filter]
static class Program
{
    static string folder, filter;
    static UiPainter painter;
    static UiMeshBuilder builder;

    static void Main(string[] args)
    {
        var atlas = new UiFontAtlas(File.ReadAllBytes(args[0])); folder = args[1]; filter = args.Length > 2 ? args[2] : "";
        Directory.CreateDirectory(folder);
        painter = new UiPainter(atlas); builder = new UiMeshBuilder(atlas);
        Boards.All(painter, Save);
    }

    static void Save(string name, UiDrawList list, uint background)
    {
        if (!name.Contains(filter)) return;
        var mesh = new UiMeshData(); builder.Build(list, mesh);
        using var w = new BinaryWriter(File.Create(Path.Combine(folder, name + ".ui")));
        w.Write(list.Width); w.Write(list.Height); w.Write(background); w.Write(mesh.VertexCount);
        for (int i = 0; i < mesh.VertexCount; i++)
        {
            var v = mesh.Vertices[i];
            w.Write(v.Position.X); w.Write(v.Position.Y); w.Write(v.Position.Z);
            foreach (var q in new[] { v.Local, v.Shape, v.Atlas, v.Fill, v.Edge }) { w.Write(q.X); w.Write(q.Y); w.Write(q.Z); w.Write(q.W); }
        }
        var models = list.Elements.FindAll(e => e.Kind == UiKind.Model); w.Write(models.Count);
        foreach (var m in models)
        {
            w.Write(m.Item != ItemId.None ? ItemTable.Get(m.Item).Model : m.ModelName ?? "");
            w.Write(m.X); w.Write(m.Y); w.Write(m.W); w.Write(m.H); w.Write(m.Depth); w.Write(m.Spin); w.Write((byte)m.State);
        }
        Console.WriteLine($"{name}: {mesh.VertexCount / 4} quads, {models.Count} models");
    }
}
