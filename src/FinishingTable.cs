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
    private enum Position { Pommel, Handle, Guard, Blade, Coats }
    private readonly ItemStack?[] contents = new ItemStack?[5];

    internal void Interact(IPlayer player, Vec3d hit)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot;
        if (hand.Itemstack?.Collectible.Tool == EnumTool.Hammer)
        {
            FitPommel(player);
            return;
        }

        if (hit.Z >= .29 && hit.X > .76) return;
        var position = hit.Z < .29 ? Position.Coats : hit.X switch
        {
            < .14 => Position.Pommel,
            < .26 => Position.Handle,
            < .36 => Position.Guard,
            _ => Position.Blade
        };
        ref var stored = ref contents[(int)position];
        if (hand.Itemstack is { } held)
        {
            if (stored != null || !Fits(position, held)) return;
            stored = hand.TakeOut(1);
            hand.MarkDirty();
        }
        else if (stored != null)
        {
            hand.Itemstack = stored;
            hand.MarkDirty();
            stored = null;
        }
        else return;
        MarkDirty(true);
    }

    private static bool Fits(Position position, ItemStack stack) => position switch
    {
        Position.Pommel => HephTechMod.BeaconPommel(stack) != null,
        Position.Blade => stack.Collectible.Tool == EnumTool.Sword,
        _ => stack.Collectible is Item
    };

    private void FitPommel(IPlayer player)
    {
        var sword = contents[(int)Position.Blade];
        string? beacon = HephTechMod.BeaconPommel(contents[(int)Position.Pommel]);
        if (player is not IServerPlayer server) return;
        string? error = sword == null || beacon == null ? "table-missing-parts" :
            sword.Attributes.HasAttribute(HephTechMod.Pommel) ? "has-pommel" :
            !SmithManual.HasLearned(player.Entity, "pommel") ? "learn-pommel" :
            !ReferenceEntity.HasManualNear(Api.World, player, Pos, "pommel") ? "missing-reference-pommel" : null;
        if (error != null)
        {
            server.SendIngameError("hephtech-finishing", Lang.Get($"hephtech:{error}"));
            return;
        }

        sword!.Attributes.SetString(HephTechMod.Pommel, beacon!);
        contents[(int)Position.Pommel] = null;
        MarkDirty(true);
        server.SendMessage(GlobalConstants.GeneralChatGroup, Lang.Get($"hephtech:pommel-{beacon}"), EnumChatType.Notification);
    }

    internal void AppendInfo(StringBuilder info)
    {
        foreach (Position position in Enum.GetValues<Position>())
            info.AppendLine(Lang.Get("hephtech:table-slot", Lang.Get($"hephtech:slot-{position.ToString().ToLowerInvariant()}"),
                contents[(int)position]?.GetName() ?? Lang.Get("hephtech:empty-slot")));
        info.AppendLine(Lang.Get("hephtech:table-help"));
    }

    public override void OnBlockBroken(IPlayer byPlayer = null!)
    {
        if (Api.Side == EnumAppSide.Server)
            foreach (var stack in contents)
                if (stack != null) Api.World.SpawnItemEntity(stack, Pos.ToVec3d().Add(.5, .5, .5));
        Array.Clear(contents);
        base.OnBlockBroken(byPlayer);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        for (int i = 0; i < contents.Length; i++)
            if (contents[i] is { } stack) tree.SetItemstack($"slot{i}", stack);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        for (int i = 0; i < contents.Length; i++)
        {
            var stack = tree.GetItemstack($"slot{i}");
            contents[i] = stack != null && stack.ResolveBlockOrItem(world) ? stack : null;
        }
    }
}
