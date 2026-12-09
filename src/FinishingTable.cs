using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;

namespace HephaestusTechnique;

public sealed class FinishingTableBlock : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection selection)
    {
        if (selection?.Position is not { } pos || selection.Face != BlockFacing.UP ||
            world.BlockAccessor.GetBlockEntity(pos) is not FinishingTableEntity table)
            return false;
        if (world.Side == EnumAppSide.Server && world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use))
            table.Interact(player, selection.HitPosition);
        return true;
    }

    public override string GetPlacedBlockInfo(IWorldAccessor world, BlockPos pos, IPlayer player)
    {
        var info = new StringBuilder(base.GetPlacedBlockInfo(world, pos, player));
        if (world.BlockAccessor.GetBlockEntity(pos) is FinishingTableEntity table) table.AppendInfo(info);
        return info.ToString();
    }
}

public sealed class FinishingTableEntity : BlockEntity
{
    private readonly Dictionary<string, ItemStack> staged = new(StringComparer.Ordinal);
    private readonly List<ItemStack> unassigned = [];

    internal void Interact(IPlayer player, Vec3d hit)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot;
        Tray? tray = hit.Z < .29 ? Tray.Coats : hit.X switch
        {
            < .14 => Tray.Pommel,
            < .26 => Tray.Grip,
            < .36 => Tray.Guard,
            <= .76 => Tray.Blade,
            _ => null
        };

        if (hand.Itemstack?.Collectible.Tool == EnumTool.Hammer)
        {
            if (tray != null || player.Entity.Controls.Sneak)
                Fit(player, player.Entity.Controls.Sneak ? null : tray);
            return;
        }

        if (tray == null)
        {
            if (hand.Empty && unassigned.Count != 0)
            {
                hand.Itemstack = unassigned[^1];
                unassigned.RemoveAt(unassigned.Count - 1);
                Changed(hand);
            }
            return;
        }

        if (hand.Itemstack is { } held)
        {
            string? part = SwordFittings.PartFor(tray.Value, held);
            if (part == null || staged.ContainsKey(part)) return;
            staged.Add(part, hand.TakeOut(1));
        }
        else
        {
            var entry = SwordFittings.Slots.LastOrDefault(slot => slot.Tray == tray && staged.ContainsKey(slot.Slot));
            if (entry.Slot == null) return;
            hand.Itemstack = staged[entry.Slot];
            staged.Remove(entry.Slot);
        }
        Changed(hand);
    }

    private void Changed(ItemSlot hand)
    {
        hand.MarkDirty();
        MarkDirty(true);
    }

    private void Fit(IPlayer player, Tray? tray)
    {
        if (player is not IServerPlayer server) return;
        if (!staged.TryGetValue("blade", out var sword))
        {
            Error("table-missing-blade");
            return;
        }

        var chosen = SwordFittings.Slots.Where(slot => slot.Slot != "blade" &&
            (tray == null || tray == slot.Tray) && staged.ContainsKey(slot.Slot)).ToArray();
        if (chosen.Length == 0)
        {
            Error("table-missing-parts");
            return;
        }

        foreach (var (part, _) in chosen)
        {
            if (part != "pommel" || HephTechMod.BeaconPommel(staged[part]) == null) continue;
            if (!SmithManual.HasLearned(player.Entity, "pommel"))
            {
                Error("learn-pommel");
                return;
            }
            if (!ReferenceEntity.HasManualNear(Api.World, player, Pos, "pommel"))
            {
                Error("missing-reference-pommel");
                return;
            }
        }

        foreach (var (part, _) in chosen)
        {
            var component = staged[part];
            staged.Remove(part);
            if (SwordFittings.Install(sword, part, component, Api.World) is { } previous &&
                !player.InventoryManager.TryGiveItemstack(previous, true))
                Api.World.SpawnItemEntity(previous, Pos.ToVec3d().Add(.5, .95, .5));
        }
        MarkDirty(true);
        Api.World.PlaySoundAt(new AssetLocation("game:sounds/block/anvil"), server.Entity, null, false, 12, .65f);
        server.SendMessage(GlobalConstants.GeneralChatGroup,
            Lang.Get("hephtech:fitted-parts", string.Join(", ", chosen.Select(entry => SwordFittings.Name(entry.Slot)))),
            EnumChatType.Notification);

        void Error(string code) => server.SendIngameError("hephtech-finishing", Lang.Get($"hephtech:{code}"));
    }

    internal void AppendInfo(StringBuilder info)
    {
        foreach (var (part, _) in SwordFittings.Slots)
            if (staged.TryGetValue(part, out var stack))
                info.AppendLine(Lang.Get("hephtech:table-slot", SwordFittings.Name(part), stack.GetName()));
        if (unassigned.Count != 0) info.AppendLine(Lang.Get("hephtech:table-old-parts"));
        info.AppendLine(Lang.Get("hephtech:table-help"));
    }

    public override void OnBlockBroken(IPlayer byPlayer = null!)
    {
        if (Api.Side == EnumAppSide.Server)
            foreach (var stack in staged.Values.Concat(unassigned))
                Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(.5, .5, .5));
        staged.Clear();
        unassigned.Clear();
        base.OnBlockBroken(byPlayer);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        var slots = new TreeAttribute();
        foreach (var (part, stack) in staged) slots.SetItemstack(part, stack);
        tree["parts"] = slots;
        for (int i = 0; i < unassigned.Count; i++) tree.SetItemstack($"unassigned{i}", unassigned[i]);
        tree.SetInt("unassigned-count", unassigned.Count);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        staged.Clear();
        unassigned.Clear();
        if (tree.GetTreeAttribute("parts") is { } parts)
        {
            foreach (var (part, _) in SwordFittings.Slots)
                if (parts.GetItemstack(part) is { } stack && stack.ResolveBlockOrItem(world)) staged.Add(part, stack);
            for (int i = 0; i < tree.GetInt("unassigned-count"); i++)
                if (tree.GetItemstack($"unassigned{i}") is { } stack && stack.ResolveBlockOrItem(world)) unassigned.Add(stack);
            return;
        }

        Tray[] oldTrays = [Tray.Pommel, Tray.Grip, Tray.Guard, Tray.Blade, Tray.Coats];
        for (int i = 0; i < oldTrays.Length; i++)
        {
            if (tree.GetItemstack($"slot{i}") is not { } stack || !stack.ResolveBlockOrItem(world)) continue;
            if (SwordFittings.PartFor(oldTrays[i], stack) is { } part) staged.Add(part, stack);
            else unassigned.Add(stack);
        }
    }
}
