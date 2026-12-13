using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ResinGrove;

public class BlockHangingBucket : Block
{
    public BlockFacing TapFace => BlockFacing.FromCode(Variant["side"]);
    public BlockPos TapPosition(BlockPos pos) => pos.AddCopy(TapFace.Opposite);

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        PlacedPriorityInteract = true;
    }

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        if (world.Side == EnumAppSide.Client) return true;
        if (!world.Claims.TryAccess(byPlayer, blockSel.Position, EnumBlockAccessFlags.BuildOrBreak)
            || !world.Claims.TryAccess(byPlayer, TapPosition(blockSel.Position), EnumBlockAccessFlags.BuildOrBreak)) return true;
        if (world.BlockAccessor.GetBlockEntity(blockSel.Position) is BlockEntityHangingBucket be)
        {
            if (this is BlockTapAttachment && !be.HasBucket) be.HangBucket(byPlayer);
            else be.Interact(byPlayer, byPlayer.Entity.Controls.ShiftKey);
        }
        return true;
    }

    public override void OnNeighbourBlockChange(IWorldAccessor world, BlockPos pos, BlockPos neibpos)
    {
        base.OnNeighbourBlockChange(world, pos, neibpos);
        if (world.Side == EnumAppSide.Server
            && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityHangingBucket be) be.CheckSupport();
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer byPlayer, float dropQuantityMultiplier = 1) =>
        world.BlockAccessor.GetBlockEntity(pos) is BlockEntityHangingBucket be ? be.GetContents() : [];

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
        new(world.GetBlock(new AssetLocation("game:woodbucket")));

    public override bool TryPlaceBlock(IWorldAccessor world, IPlayer byPlayer, ItemStack itemstack,
        BlockSelection blockSel, ref string failureCode)
    {
        failureCode = "resingrove:hang-on-tap";
        return false;
    }
}

public sealed class BlockTapAttachment : BlockHangingBucket
{
    // The tap handle lies inside this cell, even when the rear stem extends into the log.
    private static readonly Cuboidf[] NorthSelection = [new(0.36f, 0.62f, 0.64f, 0.64f, 0.83f, 1)];
    private static readonly Cuboidf[] EastSelection = [new(0, 0.62f, 0.36f, 0.36f, 0.83f, 0.64f)];
    private static readonly Cuboidf[] SouthSelection = [new(0.36f, 0.62f, 0, 0.64f, 0.83f, 0.36f)];
    private static readonly Cuboidf[] WestSelection = [new(0.64f, 0.62f, 0.36f, 1, 0.83f, 0.64f)];

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
    {
        ItemSlot slot = byPlayer.InventoryManager.ActiveHotbarSlot;
        if (slot.Itemstack?.Item is not ItemCrowbar crowbar)
            return base.OnBlockInteractStart(world, byPlayer, blockSel);

        BlockPos pos = blockSel.Position;
        if (!world.Claims.TryAccess(byPlayer, pos, EnumBlockAccessFlags.BuildOrBreak)
            || !world.Claims.TryAccess(byPlayer, TapPosition(pos), EnumBlockAccessFlags.BuildOrBreak)
            || world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityHangingBucket { Tap: not null } attachment)
            return true;

        byPlayer.Entity.StartAnimation(crowbar.GetHeldTpUseAnimation(slot, byPlayer.Entity));
        if (world.Side == EnumAppSide.Server) attachment.DropAndRemove();
        return true;
    }

    internal static bool TryInstall(IWorldAccessor world, BlockPos pos, BlockFacing face, BlockPos root,
        AssetLocation support, ItemStack tap)
    {
        if (world.GetBlock(new AssetLocation("resingrove", $"tapattachment-{face.Code}")) is not BlockTapAttachment block)
            return false;
        world.BlockAccessor.SetBlock(block.Id, pos);
        if (world.BlockAccessor.GetBlockEntity(pos) is BlockEntityHangingBucket be && be.InstallTap(root, support, tap))
            return true;
        world.BlockAccessor.SetBlock(0, pos);
        return false;
    }

    public override Cuboidf[] GetCollisionBoxes(IBlockAccessor accessor, BlockPos pos) =>
        accessor.GetBlockEntity(pos) is BlockEntityHangingBucket { HasBucket: true }
            ? base.GetCollisionBoxes(accessor, pos) : [];

    public override Cuboidf[] GetSelectionBoxes(IBlockAccessor accessor, BlockPos pos)
    {
        var attachment = accessor.GetBlockEntity(pos) as BlockEntityHangingBucket;
        Cuboidf[] boxes = attachment?.HasBucket == true
            ? base.GetSelectionBoxes(accessor, pos)
            : TapFace.Code switch
            {
                "east" => EastSelection,
                "south" => SouthSelection,
                "west" => WestSelection,
                _ => NorthSelection
            };
        float offset = attachment?.VisualOffset ?? 0;
        if (offset == 0) return boxes;
        float x = TapFace.Normali.X * offset, z = TapFace.Normali.Z * offset;
        return boxes.Select(box => new Cuboidf(
            Math.Clamp(box.X1 + x, 0, 1), box.Y1, Math.Clamp(box.Z1 + z, 0, 1),
            Math.Clamp(box.X2 + x, 0, 1), box.Y2, Math.Clamp(box.Z2 + z, 0, 1))).ToArray();
    }

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) =>
        (world.BlockAccessor.GetBlockEntity(pos) as BlockEntityHangingBucket)?.Tap?.Clone()
        ?? new ItemStack(world.GetItem(new AssetLocation("resingrove:tap-copper")));

    public override void OnBlockRemoved(IWorldAccessor world, BlockPos pos)
    {
        if (world.Side == EnumAppSide.Server
            && world.BlockAccessor.GetBlockEntity(pos) is BlockEntityHangingBucket { Root: { } root })
            TapRegistry.Release(world, root, pos);
        base.OnBlockRemoved(world, pos);
    }
}
