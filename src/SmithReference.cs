using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;

namespace HephaestusTechnique;

public sealed class ReferenceBlock : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection selection)
    {
        var slot = player.InventoryManager.ActiveHotbarSlot;
        if (slot.Itemstack?.Collectible is not SmithManual && !(slot.Empty && player.Entity.Controls.Sneak))
            return false;
        if (world.Side == EnumAppSide.Server && world.Claims.TryAccess(player, selection.Position, EnumBlockAccessFlags.Use) &&
            world.BlockAccessor.GetBlockEntity(selection.Position) is ReferenceEntity reference)
            reference.Interact(player, slot);
        return true;
    }

    public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer player)
    {
        var info = new StringBuilder(base.GetPlacedBlockInfo(world, pos, player));
        if (world.BlockAccessor.GetBlockEntity(pos) is ReferenceEntity reference) reference.AppendInfo(info);
        return info.ToString();
    }
}

public sealed class ReferenceEntity : BlockEntity
{
    private const int Reach = 8;
    private readonly List<ItemStack> manuals = [];

    internal static bool HasManualNear(IWorldAccessor world, IPlayer player, BlockPos anvil, string technique)
    {
        var accessor = world.BlockAccessor;
        for (int x = -Reach; x <= Reach; x++)
        for (int y = -Reach; y <= Reach; y++)
        for (int z = -Reach; z <= Reach; z++)
        {
            if (x * x + y * y + z * z > Reach * Reach) continue;
            var pos = anvil.AddCopy(x, y, z);
            if (accessor.IsValidPos(pos) && accessor.GetBlockEntity(pos) is ReferenceEntity reference &&
                reference.manuals.Any(stack => stack.Collectible is SmithManual book && book.Technique == technique) &&
                world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use)) return true;
        }
        return false;
    }

    internal void Interact(IPlayer player, ItemSlot slot)
    {
        if (slot.Itemstack?.Collectible is SmithManual book)
        {
            if (manuals.Any(stack => stack.Collectible is SmithManual held && held.Technique == book.Technique)) return;
            manuals.Add(slot.TakeOut(1));
            slot.MarkDirty();
        }
        else
        {
            if (manuals.Count == 0) return;
            var restored = manuals[^1];
            if (!player.InventoryManager.TryGiveItemstack(restored, true)) return;
            manuals.RemoveAt(manuals.Count - 1);
        }
        MarkDirty(true);
    }

    internal void AppendInfo(StringBuilder info)
    {
        info.AppendLine();
        info.AppendLine(manuals.Count == 0 ? Lang.Get("hephtech:reference-empty") :
            string.Join(", ", manuals.Select(stack => stack.GetName())));
        info.AppendLine(Lang.Get("hephtech:reference-help"));
    }

    public override void OnBlockBroken(IPlayer byPlayer = null!)
    {
        if (Api.Side == EnumAppSide.Server)
            foreach (var stack in manuals)
                Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(.5, .5, .5));
        manuals.Clear();
        base.OnBlockBroken(byPlayer);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetInt("manualCount", manuals.Count);
        for (int i = 0; i < manuals.Count; i++) tree.SetItemstack($"manual{i}", manuals[i]);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        manuals.Clear();
        for (int i = 0; i < tree.GetInt("manualCount"); i++)
            if (tree.GetItemstack($"manual{i}") is { } stack && stack.ResolveBlockOrItem(world))
                manuals.Add(stack);
    }
}
