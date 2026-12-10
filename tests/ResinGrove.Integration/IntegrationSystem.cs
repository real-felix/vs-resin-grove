using ResinGrove.Core;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace ResinGrove.Integration;

/// <summary>Runs only in the disposable world created by scripts/integration.py.</summary>
public sealed class IntegrationSystem : ModSystem
{
    private const string PhaseKey = "resingrove-integration-phase";
    private ICoreServerAPI api = null!;
    private readonly BlockPos root = new(512016, 220, 512016);
    private BlockPos BareLegacyRoot => root.AddCopy(-6, 0, 0);
    private BlockPos TapPos => root.UpCopy(1);
    private BlockPos BucketPos => TapPos.AddCopy(BlockFacing.NORTH);
    private BlockPos LeftRoot => root.AddCopy(6, 0, 0);
    private BlockPos RightRoot => root.AddCopy(12, 0, 0);
    private BlockPos LegacyTapPos => RightRoot.AddCopy(-1, 3, 0);
    private BlockPos LegacyBucketPos => LegacyTapPos.AddCopy(BlockFacing.NORTH);
    private string RegistryKey => $"resingrove:tap:{root.dimension}:{root.X}:{root.Y}:{root.Z}";

    public override void StartServerSide(ICoreServerAPI api)
    {
        this.api = api;
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            api.WorldManager.LoadChunkColumnPriority(root.X / 32, root.Z / 32,
                new ChunkLoadOptions { KeepLoaded = true, OnLoaded = () => api.Event.RegisterCallback(_ => Run(), 200) }));
    }

    private void Run()
    {
        try
        {
            byte[]? phase = api.WorldManager.SaveGame.GetData(PhaseKey);
            if (phase == null) FirstRun();
#if !LEGACY_FIXTURE
            else if (phase[0] == 1) SecondRun();
            else ThirdRun();
#endif
            api.Logger.Notification("RESINGROVE INTEGRATION PASS");
        }
        catch (Exception e) { api.Logger.Error("RESINGROVE INTEGRATION FAIL: {0}", e); }
        api.Event.RegisterCallback(_ => api.Server.ShutDown(), 500);
    }

    private void FirstRun()
    {
        CheckProductionRate();
        var recipes = api.GetSmithingRecipes().Where(r => r.Output.Code.Domain == "resingrove").ToArray();
        Check(recipes.Length == 9 && recipes.All(r => r.Output.StackSize == 2), "Nine smithing recipes must each output two taps");
        foreach (string wood in new[] { "pine", "acacia" })
        foreach (string rotation in new[] { "ud", "ns", "we" })
        foreach (string face in new[] { "north", "east", "south", "west" })
        {
            Block tapped = Block($"resingrove:tappedlog-{wood}-{rotation}-{face}");
            Check(tapped is BlockTappedLog && tapped.EntityClass == "ResinGroveTappedLog", "Tapped log class registration");
            Check(tapped.Attributes["treeFellingGroupCode"].AsString() == wood, "Tree felling species preserved");
            Check(tapped.Attributes["treeFellingGroupSpreadIndex"].AsInt() == (wood == "pine" ? 3 : 4), "Tree felling spread preserved");
            Check(tapped.PlacedPriorityInteract, "Tap gets bucket interactions before held bucket");
        }

        var blocks = api.World.BlockAccessor;
        for (int x = -3; x <= 3; x++)
        for (int y = -1; y <= 7; y++)
        for (int z = -3; z <= 3; z++) blocks.SetBlock(0, root.AddCopy(x, y, z));
        blocks.SetBlock(Block("game:soil-medium-normal").Id, root.DownCopy());
        for (int y = 0; y <= 4; y++) blocks.SetBlock(Block("game:log-grown-pine-ud").Id, root.UpCopy(y));
        blocks.SetBlock(Block("game:leaves-grown-pine").Id, root.AddCopy(1, 4, 0));
        blocks.SetBlock(Block("game:leaves-grown-pine").Id, root.AddCopy(-1, 4, 0));
        var inspection = TreeInspector.Inspect(new TreeWorld(blocks, 0), TreeWorld.Position(TapPos));
        Check(inspection.Valid && inspection.Root == TreeWorld.Position(root), "Real game log and leaf identification");

        blocks.SetBlock(Block("resingrove:tappedlog-pine-ud-north").Id, TapPos);
        var tap = (BlockEntityTappedLog)blocks.GetBlockEntity(TapPos);
        tap.Install(root, new ItemStack(api.World.GetItem(new AssetLocation("resingrove:tap-copper"))));
        Check(blocks.GetChunkAtBlockPos(root).GetModdata(RegistryKey)?.Length > 0, "Reservation lives in bottom log chunk");
        Check(TreeInspector.Inspect(new TreeWorld(blocks, 0), TreeWorld.Position(root)).Error == "already-tapped", "Duplicate tap rejected in real world");
        ItemStack[] drops = ((BlockTappedLog)tap.Block).GetDrops(api.World, TapPos, null!);
        Check(drops.Length == 2 && drops.Any(s => s.Collectible.Code.Path == "tap-copper")
            && drops.Any(s => s.Collectible.Code.Path == "log-placed-pine-ud"), "Tapped log returns log and original tap");

        blocks.SetBlock(Block("resingrove:hangingbucket-north").Id, BucketPos);
        var bucket = (BlockEntityHangingBucket)blocks.GetBlockEntity(BucketPos);
        bucket.Attach(new ItemStack(Block("game:woodbucket")));
        var state = new TreeAttribute();
        bucket.ToTreeAttributes(state);
        double hours = api.ModLoader.GetModSystem<ResinGroveSystem>().ResolveHoursPerResin(api.World, "pine");
        state.SetDouble("lastHours", api.World.Calendar.TotalHours - hours * 1.5);
        bucket.FromTreeAttributes(state, api.World);
        ItemStack[] contents = bucket.GetContents();
        Check(contents.Length == 2 && contents.Any(s => s.Collectible.Code.Path == "resin" && s.StackSize == 1), "Passive production yields vanilla resin");
        bucket.ToTreeAttributes(state);
        Check(state.GetDouble("resin") >= 1.5 && state.GetDouble("resin") < 1.6, "Fractional progress retained");
        PrepareLegacyTap();
        BuildPine(BareLegacyRoot);
        BlockPos bare = BareLegacyRoot.UpCopy();
        blocks.SetBlock(Block("resingrove:tappedlog-pine-ud-south").Id, bare);
        ((BlockEntityTappedLog)blocks.GetBlockEntity(bare)).Install(BareLegacyRoot, TapStack());
        api.WorldManager.SaveGame.StoreData(PhaseKey, new byte[] { 1 });
        api.Logger.Notification("RESINGROVE: registered recipes, tree validation, drops, production verified; saving for restart");
    }

    private void BuildPine(BlockPos stem)
    {
        var blocks = api.World.BlockAccessor;
        blocks.SetBlock(Block("game:soil-medium-normal").Id, stem.DownCopy());
        for (int y = 0; y <= 4; y++) blocks.SetBlock(Block("game:log-grown-pine-ud").Id, stem.UpCopy(y));
        blocks.SetBlock(Block("game:leaves-grown-pine").Id, stem.AddCopy(1, 4, 0));
        blocks.SetBlock(Block("game:leaves-grown-pine").Id, stem.AddCopy(-1, 4, 0));
    }

    private ItemStack TapStack() => new(api.World.GetItem(new AssetLocation("resingrove:tap-copper")));

#if !LEGACY_FIXTURE
    private void SecondRun()
    {
        Check(api.ModLoader.GetModSystem<ResinGroveSystem>().Config.HoursPerResin == null,
            "Following vanilla remains the default after config save and reload");
        var blocks = api.World.BlockAccessor;
        Check(blocks.GetBlockEntity(TapPos) is BlockEntityTappedLog, "Tapped log survived restart");
        var tap = (BlockEntityTappedLog)blocks.GetBlockEntity(TapPos);
        Check(tap.Root?.Equals(root) == true && tap.Tap?.Collectible.Code.Path == "tap-copper", "Tap root and metal survived restart");
        Check(blocks.GetChunkAtBlockPos(root).GetModdata(RegistryKey)?.Length > 0, "Root reservation survived restart");
        Check(blocks.GetBlockEntity(BucketPos) is BlockEntityHangingBucket, "Hanging bucket survived restart");
        var bucket = (BlockEntityHangingBucket)blocks.GetBlockEntity(BucketPos);
        ItemStack[] contents = bucket.GetContents();
        Check(contents.Any(s => s.Collectible.Code.Path == "woodbucket")
            && contents.Any(s => s.Collectible.Code.Path == "resin" && s.StackSize >= 1), "Bucket and resin survived restart");
        CheckLegacyMigration();
        Check(blocks.GetBlockEntity(BareLegacyRoot.UpCopy()) is BlockEntityTappedLog { Tap: not null }
            && TapRegistry.IsReserved(api.World, BareLegacyRoot), "Old bare tap and reservation survived upgrade");
        blocks.SetBlock(0, TapPos);
        Check(blocks.GetBlock(BucketPos).Id == 0, "Removing tapped log safely removes hanging bucket");
        Check(blocks.GetChunkAtBlockPos(root).GetModdata(RegistryKey) == null, "Removing tap releases root reservation");
        CheckNewAttachment();
        CheckMountGeometry();
        api.WorldManager.SaveGame.StoreData(PhaseKey, new byte[] { 2 });
        api.Logger.Notification("RESINGROVE: old bare tap and filled bucket survived; new attachments and model edge cases verified");
    }

    private void CheckNewAttachment()
    {
        var blocks = api.World.BlockAccessor;
        BuildPine(root);
        Block original = blocks.GetBlock(TapPos);
        Check(BlockTapAttachment.TryInstall(api.World, BucketPos, BlockFacing.NORTH, root, original.Code, TapStack()),
            "Install a tap beside the existing grown log");
        Check(blocks.GetBlock(TapPos).Id == original.Id, "Tapping does not replace the grown log");
        var attachment = (BlockEntityHangingBucket)blocks.GetBlockEntity(BucketPos);
        Check(!attachment.HasBucket && attachment.GetContents().Length == 1, "Bare tap drops only its own item");
        Check(TapRegistry.IsReserved(api.World, root), "New tap reserves the actual tree root");
        Check(TreeInspector.Inspect(new TreeWorld(blocks, 0), TreeWorld.Position(TapPos)).Error == "already-tapped",
            "New attachment is detected by trunk inspection");
        attachment.Attach(new ItemStack(Block("game:woodbucket")));
        var state = new TreeAttribute();
        attachment.ToTreeAttributes(state);
        state.SetDouble("resin", 1.25);
        attachment.FromTreeAttributes(state, api.World);
        attachment.MarkDirty();
    }

    private void ThirdRun()
    {
        var blocks = api.World.BlockAccessor;
        Check(blocks.GetBlock(TapPos).Code.Path == "log-grown-pine-ud", "Grown log survives reload");
        var attachment = (BlockEntityHangingBucket)blocks.GetBlockEntity(BucketPos);
        Check(attachment.HasBucket && attachment.Tap?.Item?.Code.Path == "tap-copper"
            && attachment.Root?.Equals(root) == true && TapRegistry.IsReserved(api.World, root),
            "Attachment, bucket, metal, and reservation survive reload");
        var state = new TreeAttribute();
        attachment.ToTreeAttributes(state);
        Check(state.GetDouble("resin") >= 1.25, "New attachment retains fractional resin");
        blocks.SetBlock(0, TapPos);
        Check(blocks.GetBlock(TapPos).Id == 0, "Fixture removed the original log");
        // The game may dispatch the neighbour update on a later tick. Exercise the same
        // support check used by neighbour updates and by the periodic fallback.
        attachment.CheckSupport();
        Check(blocks.GetBlock(BucketPos).Id == 0, "Removing the original log removes its attachment");
        Check(!TapRegistry.IsReserved(api.World, root), "Removing the original log releases its reservation");
    }

    private static void CheckMountGeometry()
    {
        foreach (BlockFacing face in BlockFacing.HORIZONTALS)
        foreach (float width in new[] { 0.125f, 1f, 1.75f })
        {
            MeshData mesh = CubeMeshUtil.GetCube();
            for (int i = 0; i < mesh.VerticesCount * 3; i++)
                mesh.xyz[i] = mesh.xyz[i] * (i % 3 == 1 ? 0.5f : width / 2) + 0.5f;
            float expected = (width - 1) / 2;
            float? offset = TapMount.SampleMesh(mesh, face);
            Check(offset is float value && Math.Abs(value - expected) < 1e-5f,
                $"Bark surface at spout height for {face.Code}, width {width}: {offset} vs {expected}");
        }
        Check(TapMount.StemDepth > (1 - 0.0625f) / 2,
            "Extended stem bridges even the thinnest centered trunk without a visible mesh");
    }

#endif

    private void PrepareLegacyTap()
    {
        var blocks = api.World.BlockAccessor;
        for (int x = 4; x <= 14; x++)
        for (int y = -1; y <= 7; y++)
        for (int z = -3; z <= 3; z++) blocks.SetBlock(0, root.AddCopy(x, y, z));
        foreach (BlockPos trunk in new[] { LeftRoot, RightRoot })
        {
            blocks.SetBlock(Block("game:soil-medium-normal").Id, trunk.DownCopy());
            for (int y = 0; y <= 4; y++)
            {
                int dx = trunk.Equals(RightRoot) && y >= 2 ? -1 : 0;
                blocks.SetBlock(Block("game:log-grown-acacia-ud").Id, trunk.AddCopy(dx, y, 0));
            }
            int crownX = trunk.Equals(RightRoot) ? -1 : 0;
            blocks.SetBlock(Block("game:leaves-grown-acacia").Id, trunk.AddCopy(crownX - 1, 4, 0));
            blocks.SetBlock(Block("game:leaves-grown-acacia").Id, trunk.AddCopy(crownX + 1, 4, 0));
        }
        foreach (var (x, y) in new[] { (7, 5), (8, 6), (9, 6), (10, 5) })
            blocks.SetBlock(Block("game:log-grown-acacia-ud").Id, root.AddCopy(x, y, 0));
        var upper = TreeInspector.Inspect(new TreeWorld(blocks, 0), TreeWorld.Position(LegacyTapPos));
        Check(upper.Valid && upper.Root == TreeWorld.Position(RightRoot), "Tap above a real diagonal trunk finds its own base");

        blocks.SetBlock(Block("resingrove:tappedlog-acacia-ud-north").Id, LegacyTapPos);
        var legacy = (BlockEntityTappedLog)blocks.GetBlockEntity(LegacyTapPos);
        // Reproduce the old bug: the tap on the right tree reserved the left root.
        legacy.Install(LeftRoot, new ItemStack(api.World.GetItem(new AssetLocation("resingrove:tap-copper"))));
        blocks.SetBlock(Block("resingrove:hangingbucket-north").Id, LegacyBucketPos);
        var bucket = (BlockEntityHangingBucket)blocks.GetBlockEntity(LegacyBucketPos);
        bucket.Attach(new ItemStack(Block("game:woodbucket")));
        var state = new TreeAttribute();
        bucket.ToTreeAttributes(state);
        state.SetDouble("resin", 1.25);
        bucket.FromTreeAttributes(state, api.World);
        bucket.MarkDirty();
        Check(TreeInspector.Inspect(new TreeWorld(blocks, 0), TreeWorld.Position(LeftRoot)).Valid,
            "Neighboring rooted acacia stays eligible despite connected crowns and an existing tap");
        api.Logger.Notification("RESINGROVE: diagonal trunks and touching acacia crowns verified; saving legacy ownership");
    }

    private void CheckLegacyMigration()
    {
        var blocks = api.World.BlockAccessor;
        var legacy = (BlockEntityTappedLog)blocks.GetBlockEntity(LegacyTapPos);
        var bucket = (BlockEntityHangingBucket)blocks.GetBlockEntity(LegacyBucketPos);
        Check(legacy != null && bucket != null, "Legacy tap and bucket survived restart");
        // Exercise lazy repair on placement too, even if Initialize already repaired it.
        legacy!.Install(LeftRoot, legacy.Tap!.Clone());
        Check(!TapRegistry.IsReserved(api.World, LeftRoot), "Legacy reservation no longer blocks the neighboring tree");
        Check(legacy.Root?.Equals(RightRoot) == true && TapRegistry.IsReserved(api.World, RightRoot),
            "Legacy tap reserves its own diagonal trunk after migration");
        var state = new TreeAttribute();
        bucket!.ToTreeAttributes(state);
        Check(state.GetDouble("resin") >= 1.25, "Migration preserves fractional resin");
        Check(bucket.GetContents().Any(s => s.Collectible.Code.Path == "woodbucket"), "Migration preserves the vanilla bucket");

        BlockPos leftTapPos = LeftRoot.UpCopy(1);
        blocks.SetBlock(Block("resingrove:tappedlog-acacia-ud-north").Id, leftTapPos);
        var leftTap = (BlockEntityTappedLog)blocks.GetBlockEntity(leftTapPos);
        leftTap.Install(LeftRoot, new ItemStack(api.World.GetItem(new AssetLocation("resingrove:tap-iron"))));
        Check(TapRegistry.IsReserved(api.World, LeftRoot), "Both acacias now have separate persistent tap reservations");
        TapRegistry.Release(api.World, LeftRoot, LegacyTapPos);
        Check(TapRegistry.IsReserved(api.World, LeftRoot), "A former owner cannot erase the neighboring tap reservation");
        Check(!TapRegistry.TryMove(api.World, LeftRoot, RightRoot, leftTapPos), "Migration never overwrites a live competing tap");
        Check(TapRegistry.IsReserved(api.World, LeftRoot) && TapRegistry.IsReserved(api.World, RightRoot),
            "Conflicting migration preserves both reservations");
        BlockPos unloaded = root.AddCopy(10000, 0, 10000);
        Check(blocks.GetChunkAtBlockPos(unloaded) == null, "Unloaded reservation fixture is outside loaded chunks");
        TapRegistry.Reserve(api.World, LeftRoot, unloaded);
        Check(TapRegistry.IsReserved(api.World, LeftRoot)
            && !TapRegistry.TryMove(api.World, RightRoot, LeftRoot, LegacyTapPos),
            "Unloaded reservations are preserved during lookup and migration");
        TapRegistry.Reserve(api.World, LeftRoot, leftTapPos);
        blocks.SetBlock(0, LegacyTapPos);
        Check(blocks.GetBlock(LegacyBucketPos).Id == 0, "Migrated tap still releases its bucket on removal");
        Check(!TapRegistry.IsReserved(api.World, RightRoot) && TapRegistry.IsReserved(api.World, LeftRoot),
            "Removing migrated tap frees only its own root");
        api.Logger.Notification("RESINGROVE: legacy root migration, retained resin, and owner-safe reservation cleanup verified");
    }

    private void CheckProductionRate()
    {
        var system = api.ModLoader.GetModSystem<ResinGroveSystem>();
        Check(system.Config.HoursPerResin == null, "New configs follow vanilla by default");
        foreach (string wood in new[] { "pine", "acacia" })
        {
            Block vanilla = Block($"game:log-resinharvested-{wood}-ud");
            var properties = vanilla.Attributes["transientProps"];
            double vanillaHours = (properties.AsObject<TransientProperties>()
                ?? throw new Exception("Missing vanilla transient properties: " + wood)).InGameHours;
            Check(system.ResolveHoursPerResin(api.World, wood) == vanillaHours, "Default rate matches vanilla " + wood);
            JToken token = properties.Token ?? throw new Exception("Missing vanilla transient JSON: " + wood);
            JToken original = token["inGameHours"]?.DeepClone() ?? throw new Exception("Missing vanilla regrowth hours: " + wood);
            try
            {
                // Simulate another mod changing this species' resolved block properties.
                double patchedHours = vanillaHours + 12;
                token["inGameHours"] = patchedHours;
                Check(system.ResolveHoursPerResin(api.World, wood) == patchedHours, "Patched vanilla rates are respected");
                system.Config.HoursPerResin = 5.5;
                Check(system.ResolveHoursPerResin(api.World, wood) == 5.5, "Explicit production override wins");
            }
            finally
            {
                token["inGameHours"] = original;
                system.Config.HoursPerResin = null;
            }
        }
        foreach (double invalid in new[] { 0d, -1, double.NaN, double.PositiveInfinity })
        {
            var config = new ResinGroveConfig { HoursPerResin = invalid };
            config.Validate();
            Check(config.HoursPerResin == null, "Invalid production overrides fall back to vanilla");
        }
        var existing = new ResinGroveConfig { HoursPerResin = 24 };
        existing.Validate();
        Check(existing.HoursPerResin == 24, "Existing numeric configs retain their override");
        api.Logger.Notification("RESINGROVE: vanilla resin defaults, patched values, and explicit overrides verified");
    }

    private Block Block(string code) => api.World.GetBlock(new AssetLocation(code)) is { Id: > 0 } block
        ? block : throw new Exception("Missing block: " + code);
    private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
}
