using System.Linq;
using System.Numerics;
using Chum.Presentation;
using Xunit;

public class IslandBlockTests
{
    [Fact]
    public void From_the_sea_the_island_is_a_few_pieces()
    {
        var map = WorldMap.Shared; var chunks = IslandMesh.Chunks(map); var blocks = IslandMesh.Blocks(chunks);
        Assert.Equal(chunks.Length, blocks.Sum(b => b.Chunks.Length)); Assert.Equal(chunks.Length, blocks.SelectMany(b => b.Chunks).Select(c => (c.X, c.Z)).Distinct().Count());
        int Pieces(Vector3 eye) => blocks.Sum(b => { float d = IslandMesh.Distance(b, eye); return d > IslandMesh.BlocksFrom(false) ? IslandMesh.Lost(b.MaxHeight, d, eye) ? 0 : 1 : b.Chunks.Count(c => !IslandMesh.Lost(c.MaxHeight, IslandMesh.Distance(c, eye), eye)); });
        Assert.InRange(Pieces(new Vector3(60, 1, -480)), 5, 45);          // far out, all the way round: it was 171
        Assert.InRange(Pieces(new Vector3(0, 1.5f, -88)), 40, 130);       // at the camp
        // The same ground as before, only in one piece.
        var one = IslandMesh.Build(map, blocks[0]); var parts = blocks[0].Chunks.Select(c => IslandMesh.Build(map, c, IslandMesh.Lods - 1)).ToArray();
        Assert.Equal(parts.Sum(p => p.VertexCount), one.VertexCount); Assert.Equal(parts.Sum(p => p.IndexCount), one.IndexCount); var last = parts[^1];
        Assert.Equal(last.Positions[last.Indices[last.IndexCount - 1]], one.Positions[one.Indices[one.IndexCount - 1]]); Assert.Equal(last.Normals[0], one.Normals[one.VertexCount - last.VertexCount]);
        Assert.All(one.Positions.Take(one.VertexCount), v => Assert.True(Vector3.Abs(v - blocks[0].Centre).X <= blocks[0].Extents.X + 0.01f && Vector3.Abs(v - blocks[0].Centre).Z <= blocks[0].Extents.Z + 0.01f));
    }
}
