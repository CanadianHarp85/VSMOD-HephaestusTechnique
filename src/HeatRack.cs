using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

public sealed class HeatRackBlock : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection selection)
    {
        if (selection == null || world.BlockAccessor.GetBlockEntity(selection.Position) is not HeatRackEntity rack) return false;
        if (world.Side == EnumAppSide.Server && world.Claims.TryAccess(player, selection.Position, EnumBlockAccessFlags.Use))
            rack.Interact(player, selection);
        return true;
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer player, float multiplier = 1)
    {
        if (world.BlockAccessor.GetBlockEntity(pos) is HeatRackEntity { Occupied: true } rack)
            return [rack.Pack()];
        return base.GetDrops(world, pos, player, multiplier);
    }
}

public sealed class HeatRackEntity : BlockEntity
{
    internal const int Shelves = 6;
    internal const int Width = 3;
    private const string RackKey = "hephtechHeatRack";
    internal const string MoldKey = "hephtechMoldState";
    private const string RateKey = "hephtechMoldOriginalRate";
    internal const float CoolingMultiplier = 1.15f;
    private readonly ItemStack?[] slots = new ItemStack?[Shelves * Width];
    internal bool Occupied => slots.Any(stack => stack != null);

    internal static bool IsIngot(ItemStack stack) => stack.Block is BlockIngotMold;
    internal static bool IsFlat(ItemStack stack) => stack.Block is BlockToolMold &&
        stack.Block.Attributes?["moldrackable"].AsBool(false) == true;

    internal static int FindSpace(bool incomingIngot, IReadOnlyList<bool?> types)
    {
        if (types.Any(value => value == false) || (!incomingIngot && types.Any(value => value != null))) return -1;
        for (int i = 0; i < types.Count; i++) if (types[i] == null) return i;
        return -1;
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);
        if (byItemStack?.Attributes.GetTreeAttribute(RackKey) is not { } stored) return;
        Read(stored, Api.World);
        foreach (var stack in slots.OfType<ItemStack>()) ChangeCooling(stack, true);
        MarkDirty(true);
    }

    internal void Interact(IPlayer player, BlockSelection selection)
    {
        int shelf = Math.Clamp((int)(selection.HitPosition.Y * Shelves), 0, Shelves - 1);
        int first = shelf * Width;
        var world = Api.World;
        var hand = player.InventoryManager.ActiveHotbarSlot;
        var side = Pos.AddCopy(selection.Face);
        var accessor = world.BlockAccessor;
        bool transfer = player.Entity.Controls.Sneak && hand.Empty && selection.Face.IsHorizontal &&
            accessor.IsValidPos(side) && world.Claims.TryAccess(player, side, EnumBlockAccessFlags.BuildOrBreak);
        if (hand.Itemstack is { Collectible: CrucibleShank } shank)
        {
            if (TryDeposit(shelf, shank)) hand.MarkDirty();
            return;
        }
        ItemStack? incoming = hand.Itemstack;
        BlockEntity? source = transfer ? accessor.GetBlockEntity(side) : null;
        if (source is BlockEntityToolMold or BlockEntityIngotMold)
        {
            var state = new TreeAttribute();
            source.ToTreeAttributes(state);
            // Paired ground molds are physically two molds. Use individually placed molds.
            if (source is BlockEntityIngotMold && state.GetInt("quantityMolds") != 1) return;
            incoming = state.GetItemstack("moldLeft")?.Clone() ?? new ItemStack(source.Block);
            incoming.Attributes[MoldKey] = state;
        }
        if (incoming != null)
        {
            bool ingot = IsIngot(incoming);
            if (!ingot && !IsFlat(incoming)) return;
            int slot = FindSpace(ingot, slots.Skip(first).Take(Width).Select(s => s == null ? (bool?)null : IsIngot(s)).ToArray());
            if (slot < 0) return;
            ItemStack? stored;
            if (source is BlockEntityToolMold or BlockEntityIngotMold)
            {
                stored = incoming;
                accessor.SetBlock(0, side);
            }
            else stored = hand.TakeOut(1);
            if (stored == null) return;
            ChangeCooling(stored, true);
            slots[first + slot] = stored;
            hand.MarkDirty();
            MarkDirty(true);
            return;
        }

        int index = first + Width - 1;
        while (index >= first && slots[index] == null) index--;
        if (index < first || slots[index] is not { } item) return;
        if (item.Attributes.GetTreeAttribute(MoldKey) is { } contents)
        {
            if (!transfer) return;
            if (!PlaceMold(world, player, side, item, () => ChangeCooling(item, false))) return;
        }
        else
        {
            hand.Itemstack = item;
            hand.MarkDirty();
        }
        slots[index] = null;
        MarkDirty(true);
    }

    internal bool TryDeposit(int shelf, ItemStack shank)
    {
        if (CrucibleShank.Carried(shank, Api.World) is not { } mold || !TryAccept(shelf, mold)) return false;
        shank.Attributes.RemoveAttribute(CrucibleShank.PayloadKey);
        return true;
    }

    internal bool TryAccept(int shelf, ItemStack mold)
    {
        bool ingot = IsIngot(mold);
        if (shelf is < 0 or >= Shelves || (!ingot && !IsFlat(mold))) return false;
        int first = shelf * Width;
        int offset = FindSpace(ingot, slots.Skip(first).Take(Width)
            .Select(s => s == null ? (bool?)null : IsIngot(s)).ToArray());
        if (offset < 0) return false;
        ChangeCooling(mold, true);
        slots[first + offset] = mold;
        MarkDirty(true);
        return true;
    }

    internal static bool PlaceMold(IWorldAccessor world, IPlayer player, BlockPos side, ItemStack item,
        Action? beforeRestore = null)
    {
        if (item.Attributes.GetTreeAttribute(MoldKey) is not { } contents || item.Block == null) return false;
        var accessor = world.BlockAccessor;
        var below = side.DownCopy();
        if (!accessor.IsValidPos(side) || !accessor.IsValidPos(below) ||
            !world.Claims.TryAccess(player, side, EnumBlockAccessFlags.BuildOrBreak) ||
            accessor.GetBlock(side, BlockLayersAccess.Solid).Id != 0 ||
            accessor.GetBlock(side, BlockLayersAccess.Fluid).Id != 0 ||
            !accessor.GetBlock(below).SideSolid[BlockFacing.UP.Index]) return false;
        accessor.SetBlock(item.Block.Id, side, item);
        if (accessor.GetBlockEntity(side) is not { } placed || placed is not (BlockEntityToolMold or BlockEntityIngotMold))
        {
            accessor.SetBlock(0, side);
            return false;
        }
        beforeRestore?.Invoke();
        var placedState = new TreeAttribute();
        placed.ToTreeAttributes(placedState);
        foreach (var key in new[] { "contents", "contentsLeft", "contentsRight", "fillLevel", "fillLevelLeft",
            "fillLevelRight", "shattered", "shatteredLeft", "shatteredRight", "moldLeft", "moldRight", "quantityMolds", "meshAngle" })
            if (contents.HasAttribute(key)) placedState[key] = contents[key];
        placed.FromTreeAttributes(placedState, world);
        placed.MarkDirty(true);
        return true;
    }

    private void ChangeCooling(ItemStack mold, bool inRack)
    {
        if (mold.Attributes.GetTreeAttribute(MoldKey) is not { } state) return;
        foreach (var key in new[] { "contents", "contentsLeft", "contentsRight" })
        {
            if (state.GetItemstack(key) is not { } metal || !metal.ResolveBlockOrItem(Api.World) ||
                metal.Attributes.GetTreeAttribute("temperature") is not { } temp) continue;
            if (inRack == temp.HasAttribute(RateKey)) continue;
            metal.Collectible.GetTemperature(Api.World, metal);
            if (inRack)
            {
                float original = temp.GetFloat("cooldownSpeed", 120);
                temp.SetFloat(RateKey, original);
                temp.SetFloat("cooldownSpeed", original * CoolingMultiplier);
            }
            else
            {
                temp.SetFloat("cooldownSpeed", temp.GetFloat(RateKey, 120));
                temp.RemoveAttribute(RateKey);
            }
        }
    }

    internal ItemStack Pack()
    {
        var result = new ItemStack(Block);
        var snapshot = new TreeAttribute();
        for (int i = 0; i < slots.Length; i++)
            if (slots[i]?.Clone() is { } clone)
            {
                ChangeCooling(clone, false);
                snapshot.SetItemstack("slot" + i, clone);
            }
        result.Attributes[RackKey] = snapshot;
        return result;
    }

    private void Read(ITreeAttribute tree, IWorldAccessor world)
    {
        for (int i = 0; i < slots.Length; i++)
        {
            var item = tree.GetItemstack("slot" + i);
            slots[i] = item != null && item.ResolveBlockOrItem(world) ? item : null;
        }
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] is { } stack) tree.SetItemstack("slot" + i, stack);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        Read(tree, world);
    }

    public override void GetBlockInfo(IPlayer player, StringBuilder info)
    {
        for (int shelf = Shelves - 1; shelf >= 0; shelf--)
        {
            var contents = slots.Skip(shelf * Width).Take(Width).OfType<ItemStack>().Select(s => s.GetName()).ToArray();
            info.AppendLine(Lang.Get("hephtech:heatrack-shelf", shelf + 1,
                contents.Length == 0 ? Lang.Get("hephtech:heatrack-empty") : string.Join(", ", contents)));
        }
        info.AppendLine(Lang.Get("hephtech:heatrack-help"));
    }
}
