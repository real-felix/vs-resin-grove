using System.Text;
using ResinGrove.Core;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace ResinGrove;

public sealed class BlockEntityHangingBucket : BlockEntity
{
    private ItemStack? bucket;
    private ResinProduction production = new(0, 0);
    private int capacity = 8;
    private MeshData? mesh;
    private bool removing;
    private float visualOffset;
    internal float VisualOffset => Volatile.Read(ref visualOffset);
    public ItemStack? Tap { get; private set; }
    public BlockPos? Root { get; private set; }
    private string? supportCode;
    public bool HasBucket => bucket != null;
    public BlockPos TapPosition => ((BlockHangingBucket)Block).TapPosition(Pos);

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        if (api.Side == EnumAppSide.Server) RegisterGameTickListener(Tick, 30000);
    }

    internal bool InstallTap(BlockPos root, AssetLocation support, ItemStack tap)
    {
        if (!TapRegistry.TryMove(Api.World, null, root, Pos)) return false;
        Root = root.Copy();
        Tap = tap;
        supportCode = support.ToString();
        MarkDirty(true);
        return true;
    }

    internal bool RefreshTapRoot()
    {
        if (Tap == null || !HasSupport()) return false;
        TreeInspection result = TreeInspector.FindRoot(new TreeWorld(Api.World.BlockAccessor, Pos.dimension),
            TreeWorld.Position(TapPosition));
        if (!result.Valid) return false;
        BlockPos root = TreeWorld.Position(result.Root, Pos.dimension);
        if (!TapRegistry.TryMove(Api.World, Root, root, Pos)) return false;
        if (Root?.Equals(root) != true)
        {
            Root = root;
            MarkDirty();
        }
        return true;
    }

    internal void HangBucket(IPlayer player)
    {
        if (Tap == null || HasBucket || !HasSupport()) return;
        ItemSlot slot = player.InventoryManager.ActiveHotbarSlot;
        if (slot.Itemstack?.Block is not BlockBucket vanilla || vanilla.Code != new AssetLocation("game:woodbucket")
            || !vanilla.IsEmpty(slot.Itemstack))
        {
            Interaction.Error(Api, player, "empty-bucket-required");
            return;
        }
        ItemStack stored = slot.Itemstack.Clone();
        stored.StackSize = 1;
        Attach(stored);
        if (player.WorldData.CurrentGameMode != EnumGameMode.Creative) slot.TakeOut(1);
        slot.MarkDirty();
    }

    public void Attach(ItemStack storedBucket)
    {
        bucket = storedBucket;
        production = new ResinProduction(0, Api.World.Calendar.TotalHours);
        capacity = Api.ModLoader.GetModSystem<ResinGroveSystem>().Config.BucketCapacity;
        MarkDirty(true);
    }

    public void CheckSupport()
    {
        if (Api.World.BlockAccessor.GetChunkAtBlockPos(TapPosition) == null) return;
        if (!HasSupport()) DropAndRemove();
    }

    private bool HasSupport()
    {
        Block support = Api.World.BlockAccessor.GetBlock(TapPosition);
        return Block is BlockTapAttachment
            ? supportCode != null && support.Code?.ToString() == supportCode
            : support is BlockTappedLog tapped && TapPosition.AddCopy(tapped.TapFace).Equals(Pos);
    }

    private void Tick(float dt)
    {
        CheckSupport();
        if (removing) return;
        if (Tap != null) RefreshTapRoot();
        if (HasBucket) UpdateProduction();
    }

    private void UpdateProduction()
    {
        ResinGroveSystem system = Api.ModLoader.GetModSystem<ResinGroveSystem>();
        ResinGroveConfig config = system.Config;
        capacity = config.BucketCapacity;
        TreeInspection tree = TreeInspector.Inspect(new TreeWorld(Api.World.BlockAccessor, Pos.dimension),
            TreeWorld.Position(TapPosition), allowExistingTap: true);
        string? wood = Api.World.BlockAccessor.GetBlock(TapPosition).Variant?["wood"];
        double hours = tree.Valid && wood != null ? system.ResolveHoursPerResin(Api.World, wood) : 0;
        production.Advance(Api.World.Calendar.TotalHours, hours, capacity, tree.Valid);
        // Save fractional progress too; a reload must not reset the production clock.
        MarkDirty(true);
    }

    public void Interact(IPlayer player, bool remove)
    {
        if (!HasBucket) return;
        UpdateProduction();
        int count = production.Collect();
        if (count > 0) Interaction.GiveOrDrop(Api.World, player,
            new ItemStack(Api.World.GetItem(new AssetLocation("game:resin")), count), Pos);
        if (remove)
        {
            // Resin is a discrete vanilla item: only complete units are collectible.
            if (bucket != null) Interaction.GiveOrDrop(Api.World, player, bucket.Clone(), Pos);
            if (Block is BlockTapAttachment)
            {
                bucket = null;
                production = new ResinProduction(0, Api.World.Calendar.TotalHours);
                MarkDirty(true);
                return;
            }
            removing = true;
            Api.World.BlockAccessor.SetBlock(0, Pos);
        }
        else MarkDirty(true);
    }

    public ItemStack[] GetContents()
    {
        if (HasBucket && Api.Side == EnumAppSide.Server) UpdateProduction();
        var contents = new List<ItemStack>();
        if (Tap != null) contents.Add(Tap.Clone());
        if (bucket != null) contents.Add(bucket.Clone());
        int count = (int)Math.Floor(production.Amount + 1e-9);
        if (count > 0) contents.Add(new ItemStack(Api.World.GetItem(new AssetLocation("game:resin")), count));
        return contents.ToArray();
    }

    public void DropAndRemove()
    {
        if (removing) return;
        removing = true;
        foreach (ItemStack stack in GetContents())
            Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(0.5, 0.5, 0.5));
        Api.World.BlockAccessor.SetBlock(0, Pos);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetItemstack("bucket", bucket);
        if (Tap != null) tree.SetItemstack("installedTap", Tap);
        if (Root != null)
        {
            tree.SetInt("tapRootX", Root.X);
            tree.SetInt("tapRootY", Root.Y);
            tree.SetInt("tapRootZ", Root.Z);
            tree.SetInt("tapRootDimension", Root.dimension);
        }
        if (supportCode != null) tree.SetString("supportCode", supportCode);
        tree.SetDouble("resin", production.Amount);
        tree.SetDouble("lastHours", production.LastHours);
        tree.SetInt("capacity", capacity);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldForResolving)
    {
        base.FromTreeAttributes(tree, worldForResolving);
        Tap = tree.GetItemstack("installedTap");
        Tap?.ResolveBlockOrItem(worldForResolving);
        supportCode = tree.GetString("supportCode");
        Root = tree.HasAttribute("tapRootY") ? new BlockPos(tree.GetInt("tapRootX"), tree.GetInt("tapRootY"),
            tree.GetInt("tapRootZ"), tree.GetInt("tapRootDimension")) : null;
        bucket = tree.GetItemstack("bucket");
        bucket?.ResolveBlockOrItem(worldForResolving);
        production = new ResinProduction(tree.GetDouble("resin"), tree.GetDouble("lastHours"));
        capacity = Math.Clamp(tree.GetInt("capacity", 8), 1, 32);
        mesh = null;
        if (Api?.Side == EnumAppSide.Client) MarkDirty(true);
    }

    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
    {
        if (Api is not ICoreClientAPI capi) return true;
        BlockFacing face = ((BlockHangingBucket)Block).TapFace;
        if (Block is BlockTapAttachment)
        {
            var tapItem = Tap?.Item;
            if (tapItem == null) return true;
            Block support = capi.World.BlockAccessor.GetBlock(TapPosition);
            float offset = TapMount.SurfaceOffset(capi, support, TapPosition, face);
            var texture = new BlockEntityTappedLog.TapTextureSource(tesselator.GetTextureSource(Block), tapItem.Variant["metal"]);
            tesselator.TesselateItem(tapItem, out MeshData installed, texture);
            Volatile.Write(ref visualOffset, offset);
            TapMount.ExtendStem(installed, offset);
            installed.Translate(0, 0, 1 - offset);
            installed.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0, BlockEntityTappedLog.FacingRotation(face), 0);
            mesher.AddMeshData(installed);
            if (HasBucket && BuildBucketMesh(capi, tesselator, face, offset) is { } attachedBucket)
                mesher.AddMeshData(attachedBucket);
        }
        else
        {
            mesh ??= BuildBucketMesh(capi, tesselator, face, 0);
            if (mesh != null) mesher.AddMeshData(mesh);
        }
        return true;
    }

    private MeshData? BuildBucketMesh(ICoreClientAPI capi, ITesselatorAPI tesselator, BlockFacing face, float offset)
    {
        if (capi.World.GetBlock(new AssetLocation("game:woodbucket")) is not BlockBucket vanilla) return null;
        MeshData bucketMesh = vanilla.GenMesh(capi, null, Pos);
        if (production.Amount > 0)
        {
            Shape shape = Shape.TryGet(capi, new AssetLocation("resingrove:shapes/block/resinsurface.json"));
            tesselator.TesselateShape(Block, shape, out MeshData surface);
            surface.Translate(0, 0.1f + 0.4f * (float)Math.Clamp(production.Amount / capacity, 0, 1), 0);
            bucketMesh.AddMeshData(surface);
        }
        bucketMesh.Rotate(new Vec3f(0.5f, 0.5f, 0.5f), 0, BlockEntityTappedLog.FacingRotation(face), 0);
        float translation = offset - 0.18f;
        bucketMesh.Translate(face.Normali.X * translation, 0.05f, face.Normali.Z * translation);
        return bucketMesh;
    }

    public override void GetBlockInfo(IPlayer forPlayer, StringBuilder dsc)
    {
        if (Block is BlockTapAttachment && !HasBucket)
        {
            dsc.AppendLine(Lang.Get("resingrove:tap-info"));
            return;
        }
        dsc.AppendLine(Lang.Get("resingrove:bucket-contents", (int)Math.Floor(production.Amount + 1e-9), capacity));
        dsc.AppendLine(Lang.Get("resingrove:bucket-controls"));
    }
}
