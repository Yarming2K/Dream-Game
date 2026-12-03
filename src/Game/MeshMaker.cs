using Godot;

namespace DreamGame.Game;

/// <summary>
/// Makes a mesh from plain arrays and lets go of Godot's go-between objects straight away. Handing arrays to Godot goes
/// through a Godot Array and a Variant for each one, and left to themselves those are freed later on .NET's finalizer
/// thread: in the owner's PC trace of the big drill (bec605d), freeing Godot Arrays there was a sixth of all the time
/// sampled, and the cloud's allocation trace put mesh rebuilding (damage, far models, the ground after craters) among
/// the biggest makers of them.
/// </summary>
public static class MeshMaker
{
    /// <summary>A triangle mesh from these arrays (any of the optional ones may be null).</summary>
    public static ArrayMesh Make(Vector3[] verts, Vector3[] normals, Color[] colors, int[] indices, Vector2[] uv = null, Vector2[] uv2 = null)
    {
        // One go-between array, used again for every mesh (making a new one each time was a sixth of this in a cloud
        // trace of the battle drill's arrivals), emptied after each so it doesn't hold on to the last mesh's data.
        Godot.Collections.Array arrays = _arrays ??= new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        try
        {
            Put(arrays, Mesh.ArrayType.Vertex, verts);
            Put(arrays, Mesh.ArrayType.Normal, normals);
            Put(arrays, Mesh.ArrayType.Color, colors);
            Put(arrays, Mesh.ArrayType.TexUV, uv);
            Put(arrays, Mesh.ArrayType.TexUV2, uv2);
            Put(arrays, Mesh.ArrayType.Index, indices);
            var mesh = new ArrayMesh();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return mesh;
        }
        finally
        {
            arrays.Clear();
        }
    }

    [System.ThreadStatic] private static Godot.Collections.Array _arrays;

    private static void Put(Godot.Collections.Array arrays, Mesh.ArrayType slot, Vector3[] a)
    {
        if (a == null) return;
        using Variant v = a;
        arrays[(int)slot] = v;
    }

    private static void Put(Godot.Collections.Array arrays, Mesh.ArrayType slot, Vector2[] a)
    {
        if (a == null) return;
        using Variant v = a;
        arrays[(int)slot] = v;
    }

    private static void Put(Godot.Collections.Array arrays, Mesh.ArrayType slot, Color[] a)
    {
        if (a == null) return;
        using Variant v = a;
        arrays[(int)slot] = v;
    }

    private static void Put(Godot.Collections.Array arrays, Mesh.ArrayType slot, int[] a)
    {
        if (a == null) return;
        using Variant v = a;
        arrays[(int)slot] = v;
    }
}
