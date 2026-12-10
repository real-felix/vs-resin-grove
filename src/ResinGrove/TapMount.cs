using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace ResinGrove;

internal static class TapMount
{
    internal const float SpoutHeight = 11.5f / 16;
    internal const float StemDepth = 0.53f;

    internal static void ExtendStem(MeshData mesh, float offset)
    {
        // The rear end of the held tap is the last plane of the spout on the Z axis.
        float back = float.NegativeInfinity;
        for (int i = 2; i < mesh.VerticesCount * 3; i += 3) back = Math.Max(back, mesh.xyz[i]);
        for (int i = 2; i < mesh.VerticesCount * 3; i += 3)
            if (mesh.xyz[i] == back) mesh.xyz[i] = Math.Max(back, StemDepth + offset);
    }

    internal static float SurfaceOffset(ICoreClientAPI api, Block support, BlockPos pos, BlockFacing face)
    {
        MeshData? shape = api.TesselatorManager.GetDefaultBlockMesh(support);
        float? meshOffset = shape == null ? null : SampleMesh(shape, face);
        if (meshOffset != null) return KeepTapReachable(meshOffset.Value);

        // Some blocks expose a narrower surface only via a position-dependent selection box.
        float? boxOffset = null;
        foreach (Cuboidf box in support.GetSelectionBoxes(api.World.BlockAccessor, pos) ?? [])
        {
            if (box.Y1 > SpoutHeight || box.Y2 < SpoutHeight) continue;
            bool onZ = face.Axis == EnumAxis.Z;
            if (onZ ? box.X1 > 0.5f || box.X2 < 0.5f : box.Z1 > 0.5f || box.Z2 < 0.5f) continue;
            float edge = face.Code switch
            {
                "north" => -box.Z1, "south" => box.Z2 - 1,
                "west" => -box.X1, _ => box.X2 - 1
            };
            boxOffset = Math.Max(boxOffset ?? edge, edge);
        }
        return KeepTapReachable(boxOffset ?? 0);
    }

    // Leave a portion of the spout in the attachment cell so it can still be clicked.
    internal static float KeepTapReachable(float surfaceOffset) => Math.Clamp(surfaceOffset, -0.2f, 0.5f);

    internal static float? SampleMesh(MeshData mesh, BlockFacing face)
    {
        bool onZ = face.Axis == EnumAxis.Z;
        int lateral = onZ ? 0 : 2;
        int depth = onZ ? 2 : 0;
        bool positive = face.Normali.X > 0 || face.Normali.Z > 0;
        float? surface = null;
        float[] xyz = mesh.xyz;
        for (int i = 0; i + 2 < mesh.IndicesCount; i += 3)
        {
            int a = mesh.Indices[i] * 3, b = mesh.Indices[i + 1] * 3, c = mesh.Indices[i + 2] * 3;
            float u0 = xyz[b + lateral] - xyz[a + lateral], v0 = xyz[b + 1] - xyz[a + 1];
            float u1 = xyz[c + lateral] - xyz[a + lateral], v1 = xyz[c + 1] - xyz[a + 1];
            float u = 0.5f - xyz[a + lateral], v = SpoutHeight - xyz[a + 1];
            float area = u0 * v1 - v0 * u1;
            if (Math.Abs(area) < 1e-6f) continue;
            float beta = (u * v1 - v * u1) / area;
            float gamma = (u0 * v - v0 * u) / area;
            if (beta < -1e-5f || gamma < -1e-5f || beta + gamma > 1.00001f) continue;
            float hit = xyz[a + depth] + beta * (xyz[b + depth] - xyz[a + depth])
                + gamma * (xyz[c + depth] - xyz[a + depth]);
            float offset = positive ? hit - 1 : -hit;
            surface = Math.Max(surface ?? offset, offset);
        }
        return surface;
    }
}
