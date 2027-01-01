using System.Text;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

public sealed class MetallurgyFurnaceBlock : Block
{
    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection sel)
    {
        if (sel == null || world.BlockAccessor.GetBlockEntity(sel.Position) is not MetallurgyFurnaceEntity furnace) return false;
        if (world.Side == EnumAppSide.Server && world.Claims.TryAccess(player, sel.Position, EnumBlockAccessFlags.Use))
            furnace.Interact(player, sel);
        return true;
    }

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer player, float multiplier = 1) =>
        world.BlockAccessor.GetBlockEntity(pos) is MetallurgyFurnaceEntity furnace
            ? [furnace.Pack()] : base.GetDrops(world, pos, player, multiplier);
}

/// <summary>
/// No fuel burns hot enough to melt iron, but the enclosed furnace gets more out of coke:
/// enough for iron, and with a bellows pointing at it for steel and titanium (1668 °C). Every other fuel keeps its normal heat.
/// With RetroTale installed its Molten Furnace is the only one to melt titanium, so this one stops a degree short:
/// titanium has to arrive molten, but is kept liquid here and can be poured.
/// The game's own tool molds stay closed to iron, or nobody would have to forge iron and steel tools anymore.
/// </summary>
internal static class MoltenIron
{
    internal const float Coke = 1487;
    private const float CokeWithBellows = 1682, BelowTitanium = 1667;

    // Looks for the furnace itself: early versions of RetroTale don't have it, and titanium must stay within reach there.
    internal static bool HasMoltenFurnace(IWorldAccessor world) => world.GetBlock(new AssetLocation("retrotale", "moltenfurnace")) != null;

    internal static float BellowsHeat(IWorldAccessor world) => HasMoltenFurnace(world) ? BelowTitanium : CokeWithBellows;

    internal static bool IsCoke(ItemStack fuel) => fuel.Collectible.Code.Path == "coke";

    internal static bool HasBellows(IBlockAccessor blocks, BlockPos furnace) => BlockFacing.HORIZONTALS.Any(side =>
        blocks.GetBlock(furnace.AddCopy(side)) is BlockBellows bellows && bellows.Variant["side"] == side.Opposite.Code);

    internal static bool Fits(Block mold, ItemStack? metal) =>
        mold.Code.Domain != "game" || metal?.Collectible.Variant["metal"] is not ("iron" or "meteoriciron" or "steel" or "blistersteel" or "titanium");

    internal static void Patch(Harmony harmony) =>
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityToolMold), nameof(BlockEntityToolMold.CanReceive)),
            postfix: new HarmonyMethod(typeof(MoltenIron), nameof(AfterCanReceive)));

    private static void AfterCanReceive(BlockEntityToolMold __instance, ItemStack __0, ref bool __result) => __result &= Fits(__instance.Block, __0);
}

/// <summary>Tells on a spring or trap jaw which fire its metal has to be melted in.</summary>
public sealed class CastMetal(CollectibleObject casting) : CollectibleBehavior(casting)
{
    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder info, IWorldAccessor world, bool debug)
    {
        string? fire = collObj.Variant["metal"] switch
        {
            "iron" or "meteoriciron" => "iron",
            "steel" => "steel",
            "titanium" => MoltenIron.HasMoltenFurnace(world) ? "titanium-retrotale" : "steel",
            _ => null
        };
        if (fire != null) info.AppendLine(Lang.Get("hephtech:melt-" + fire));
    }
}

public sealed class CrucibleShank : Item
{
    internal const string PayloadKey = "hephtechShankMold";
    internal static ItemStack? Carried(ItemStack stack, IWorldAccessor world) =>
        stack.Collectible is CrucibleShank && stack.Attributes.GetItemstack(PayloadKey) is { } mold &&
        mold.ResolveBlockOrItem(world) ? mold : null;

    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent entity, BlockSelection sel,
        EntitySelection target, bool firstEvent, ref EnumHandHandling handling)
    {
        if (!firstEvent || entity is not EntityPlayer { Player: { } player } ||
            !entity.Controls.Sneak || sel == null || slot.Itemstack is not { } shank ||
            Carried(shank, entity.World) is not { } mold ||
            entity.World.BlockAccessor.GetBlock(sel.Position) is HeatRackBlock or MetallurgyFurnaceBlock) return;
        handling = EnumHandHandling.PreventDefault;
        if (entity.World.Side == EnumAppSide.Server &&
            HeatRackEntity.PlaceMold(entity.World, player, sel.Position.AddCopy(sel.Face), mold))
        {
            shank.Attributes.RemoveAttribute(PayloadKey);
            slot.MarkDirty();
        }
    }

    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder info, IWorldAccessor world, bool debug)
    {
        base.GetHeldItemInfo(slot, info, world, debug);
        if (slot.Itemstack is { } stack && Carried(stack, world) is { } mold)
            info.AppendLine(Lang.Get("hephtech:shank-loaded", mold.GetName()));
    }
}

public sealed class MetallurgyFurnaceEntity : BlockEntity, IBellowsAirReceiver
{
    private const string StorageKey = "hephtechFurnace";
    internal sealed class Bay : ISlotProvider
    {
        internal readonly DummySlot Crucible = new();
        public ItemSlot[] Slots { get; } = [new DummySlot(), new DummySlot(), new DummySlot(), new DummySlot()];
        internal ItemStack? Mold;
        internal float Progress;
    }

    private readonly Bay[] bays = [new(), new()];
    private ItemStack? fuel;
    private bool lit, coke;
    private float burnSeconds, burnTemperature, heat = 20;

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        if (api.Side == EnumAppSide.Server) RegisterGameTickListener(Tick, 1000);
    }

    // Lets bellows line up with the furnace. Being attached is enough, so single strokes add nothing.
    public void BlowAirInto(IWorldAccessor world, BlockPos pos, float amount, BlockFacing direction) { }

    internal void Interact(IPlayer player, BlockSelection sel)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot;
        var hit = sel.HitPosition;
        double x = sel.Face == BlockFacing.EAST || sel.Face == BlockFacing.WEST ? hit.Z : hit.X;
        if (sel.Face == BlockFacing.SOUTH || sel.Face == BlockFacing.WEST) x = 1 - x;
        var bay = bays[x < .5 ? 0 : 1];
        var held = hand.Itemstack;
        if (x is >= .38 and <= .62)
        {
            if (held != null && held.Collectible.GetCombustibleProperties(Api.World, held, null) is { BurnDuration: > 0, BurnTemperature: > 0 })
            {
                if (fuel == null) fuel = hand.TakeOut(Math.Min(16, hand.StackSize));
                else if (fuel.Collectible.Equals(fuel, held, GlobalConstants.IgnoredStackAttributes))
                {
                    int quantity = Math.Min(16 - fuel.StackSize, hand.StackSize);
                    if (quantity > 0 && hand.TakeOut(quantity) is { } added) fuel.StackSize += added.StackSize;
                }
            }
            else if (held == null && player.Entity.Controls.Sneak)
            {
                if (fuel != null) lit = true;
            }
            else if (held == null && !lit && fuel != null) { hand.Itemstack = fuel; fuel = null; }
        }
        else if (held?.Collectible is CrucibleShank)
        {
            TryLift(bay, held);
        }
        else if (hit.Y >= .67)
        {
            if (held?.Collectible is BlockSmeltingContainer or BlockSmeltedContainer)
            {
                if (bay.Crucible.Empty) bay.Crucible.Itemstack = hand.TakeOut(1);
            }
            else if (held != null && bay.Crucible.Itemstack?.Collectible is BlockSmeltingContainer &&
                (held.Collectible.GetCombustibleProperties(Api.World, held, null) is { RequiresContainer: true, SmeltedStack: not null } ||
                 Api.ModLoader.GetModSystem<MetallurgyMixing>().AcceptsAdditive(held)) &&
                bay.Slots.FirstOrDefault(slot => slot.Empty) is { } free)
            {
                free.Itemstack = hand.TakeOut(Math.Min(hand.StackSize, held.Collectible.MaxStackSize));
                bay.Progress = 0;
            }
            else if (held == null)
            {
                if (bay.Slots.LastOrDefault(slot => !slot.Empty) is { } charge)
                {
                    hand.Itemstack = charge.Itemstack;
                    charge.Itemstack = null;
                    bay.Progress = 0;
                }
                else
                {
                    hand.Itemstack = bay.Crucible.Itemstack;
                    bay.Crucible.Itemstack = null;
                    bay.Progress = 0;
                }
            }
        }
        else if (hit.Y >= .33)
        {
            if (held == null && player.Entity.Controls.Sneak)
            {
                bool mixed = Mix(bay, bays[x < .5 ? 1 : 0], out int units);
                if (player is IServerPlayer server)
                    server.SendMessage(GlobalConstants.GeneralChatGroup,
                        mixed ? Lang.Get("hephtech:furnace-mixed", units) : Lang.Get("hephtech:furnace-no-mix"),
                        EnumChatType.Notification);
            }
            else if (held == null) Pour(bay);
        }
        else if (held?.Block is BlockToolMold or BlockIngotMold)
        {
            if (bay.Mold == null) bay.Mold = hand.TakeOut(1);
        }
        else if (held == null && bay.Mold is { } empty &&
            empty.Attributes.GetTreeAttribute(HeatRackEntity.MoldKey) == null)
        {
            hand.Itemstack = empty;
            bay.Mold = null;
        }
        hand.MarkDirty();
        MarkDirty(true);
    }

    internal static bool TryLift(Bay bay, ItemStack shank)
    {
        if (shank.Collectible is not CrucibleShank || shank.Attributes.HasAttribute(CrucibleShank.PayloadKey) ||
            bay.Mold is not { } mold || mold.Attributes.GetTreeAttribute(HeatRackEntity.MoldKey) == null)
            return false;
        shank.Attributes.SetItemstack(CrucibleShank.PayloadKey, mold);
        bay.Mold = null;
        return true;
    }

    private void Tick(float dt)
    {
        if (!lit && heat <= 20) return;
        dt = Math.Clamp(dt, 0, 2);
        if (lit && burnSeconds <= 0)
        {
            if (fuel?.Collectible.GetCombustibleProperties(Api.World, fuel, null) is { BurnDuration: > 0, BurnTemperature: > 0 } props)
            {
                burnSeconds = props.BurnDuration;
                burnTemperature = props.BurnTemperature;
                coke = MoltenIron.IsCoke(fuel);
                if (--fuel.StackSize == 0) fuel = null;
            }
            else lit = false;
        }
        float target = !lit ? 20 : !coke ? burnTemperature
            : MoltenIron.HasBellows(Api.World.BlockAccessor, Pos) ? MoltenIron.BellowsHeat(Api.World) : MoltenIron.Coke;
        heat = Math.Clamp(target, heat - dt * 25, heat + dt * 45);
        if (lit) burnSeconds -= dt;
        foreach (var bay in bays) Advance(bay, heat, dt);
        MarkDirty(true);
    }

    internal void Advance(Bay bay, float temperature, float dt)
    {
        var w = Api.World;
        if (bay.Crucible.Itemstack is not { } stack) return;
        if (temperature > stack.Collectible.GetTemperature(w, stack))
            stack.Collectible.SetTemperature(w, stack, temperature, false);
        if (stack.Collectible is not BlockSmeltingContainer crucible || !bay.Slots.Any(slot => !slot.Empty)) return;
        if (bay.Slots.Any(slot => slot.Itemstack is { } ingredient &&
            Api.ModLoader.GetModSystem<MetallurgyMixing>().AcceptsAdditive(ingredient))) return;
        if (!crucible.CanSmelt(w, bay, stack, null) || temperature < crucible.GetMeltingPoint(w, bay, bay.Crucible)) return;
        foreach (var slot in bay.Slots)
            if (slot.Itemstack is { } item) item.Collectible.SetTemperature(w, item, temperature, false);
        bay.Progress += dt;
        if (bay.Progress < crucible.GetMeltingDuration(w, bay, bay.Crucible)) return;
        var output = new DummySlot();
        crucible.DoSmelt(w, bay, bay.Crucible, output);
        if (!output.Empty) bay.Crucible.Itemstack = output.Itemstack;
        bay.Progress = 0;
    }

    internal bool Mix(Bay source, Bay destination, out int units) =>
        Api.ModLoader.GetModSystem<MetallurgyMixing>().TryMix(Api.World, source, destination, heat, out units);

    internal int Pour(Bay bay)
    {
        var w = Api.World;
        if (bay.Crucible.Itemstack is not { Collectible: BlockSmeltedContainer crucible } stack ||
            bay.Mold?.Block is not { } block) return 0;
        var (metal, available) = crucible.GetContents(w, stack);
        if (metal == null || available <= 0 || crucible.HasSolidifed(stack, metal, w)) return 0;
        bool ingot = block is BlockIngotMold;
        string metalName = metal.Collectible.LastCodePart();
        if (ingot)
        {
            if (metal.Collectible is not Item || metal.Collectible.FirstCodePart() != "ingot") return 0;
        }
        else if (block is not BlockToolMold || !HasResult(block, metalName, w) || !MoltenIron.Fits(block, metal)) return 0;
        var state = bay.Mold.Attributes.GetTreeAttribute(HeatRackEntity.MoldKey) ?? new TreeAttribute();
        string suffix = ingot ? "Left" : "";
        if (state.GetBool("shattered" + suffix)) return 0;
        string key = "contents" + suffix, fill = "fillLevel" + suffix;
        int previous = state.GetInt(fill);
        var old = state.GetItemstack(key);
        if (old != null && (!old.ResolveBlockOrItem(w) ||
            !old.Collectible.Equals(old, metal, GlobalConstants.IgnoredStackAttributes))) return 0;
        int quantity = Math.Min(available, Math.Max(0, (ingot ? 100 : block.Attributes["requiredUnits"].AsInt(100)) - previous));
        if (quantity == 0) return 0;
        int left = available - quantity;
        Block? emptied = left == 0 ? w.GetBlock(crucible.CodeWithVariant("type", "fired")) : null;
        if (left == 0 && emptied == null) return 0;
        float temperature = stack.Collectible.GetTemperature(w, stack);
        var output = metal.Clone();
        output.StackSize = 1;
        output.Collectible.SetTemperature(w, output, temperature, false);
        output.Attributes.GetTreeAttribute("temperature")?.SetFloat("cooldownSpeed", 300);
        state.SetItemstack(key, output);
        state.SetInt(fill, previous + quantity);
        state.SetFloat("meshAngle", 0);
        if (ingot)
        {
            state.SetInt("quantityMolds", 1);
            var originalMold = bay.Mold.Clone();
            originalMold.Attributes.RemoveAttribute(HeatRackEntity.MoldKey);
            state.SetItemstack("moldLeft", originalMold);
        }
        bay.Mold.Attributes[HeatRackEntity.MoldKey] = state;
        if (emptied != null) bay.Crucible.Itemstack = new ItemStack(emptied);
        else stack.Attributes.SetInt("units", left);
        return quantity;
    }

    private static bool HasResult(Block mold, string metal, IWorldAccessor world)
    {
        var attrs = mold.Attributes;
        if (attrs == null) return false;
        JsonItemStack[] options = attrs["drop"].AsObject<JsonItemStack?>(null, mold.Code.Domain) is { } one
            ? [one] : attrs["drops"].AsObject<JsonItemStack[]>([], mold.Code.Domain);
        return options.Length > 0 && options.All(result =>
        {
            if (result?.Code == null) return false;
            var loc = new AssetLocation(result.Code.Domain, result.Code.Path.Replace("{metal}", metal));
            return result.Type == EnumItemClass.Block ? world.GetBlock(loc) != null : world.GetItem(loc) != null;
        });
    }

    private TreeAttribute Write()
    {
        var state = new TreeAttribute();
        if (fuel != null) state.SetItemstack("fuel", fuel);
        state.SetBool("lit", lit);
        state.SetBool("coke", coke);
        state.SetFloat("burn", burnSeconds);
        state.SetFloat("temperature", burnTemperature);
        state.SetFloat("heat", heat);
        for (int i = 0; i < bays.Length; i++)
        {
            var bay = bays[i];
            if (bay.Crucible.Itemstack is { } crucible) state.SetItemstack($"crucible{i}", crucible);
            if (bay.Mold != null) state.SetItemstack($"mold{i}", bay.Mold);
            state.SetFloat($"progress{i}", bay.Progress);
            for (int j = 0; j < bay.Slots.Length; j++)
                if (bay.Slots[j].Itemstack is { } charge) state.SetItemstack($"charge{i}-{j}", charge);
        }
        return state;
    }

    private void Read(ITreeAttribute state, IWorldAccessor world)
    {
        ItemStack? Get(string key) => state.GetItemstack(key) is { } stack && stack.ResolveBlockOrItem(world) ? stack : null;
        fuel = Get("fuel");
        lit = state.GetBool("lit");
        coke = state.GetBool("coke");
        burnSeconds = state.GetFloat("burn");
        burnTemperature = state.GetFloat("temperature");
        heat = state.GetFloat("heat", 20);
        for (int i = 0; i < bays.Length; i++)
        {
            var bay = bays[i];
            bay.Crucible.Itemstack = Get($"crucible{i}");
            bay.Mold = Get($"mold{i}");
            bay.Progress = state.GetFloat($"progress{i}");
            for (int j = 0; j < bay.Slots.Length; j++) bay.Slots[j].Itemstack = Get($"charge{i}-{j}");
        }
    }

    internal ItemStack Pack()
    {
        var item = new ItemStack(Block);
        var state = Write();
        state.SetBool("lit", false);
        state.SetFloat("burn", 0);
        state.SetFloat("heat", 20);
        item.Attributes[StorageKey] = state.Clone();
        return item;
    }

    public override void OnBlockPlaced(ItemStack? byItemStack = null)
    {
        base.OnBlockPlaced(byItemStack);
        if (byItemStack?.Attributes.GetTreeAttribute(StorageKey) is { } state) Read(state.Clone(), Api.World);
        MarkDirty(true);
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree[StorageKey] = Write();
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        Read(tree.GetTreeAttribute(StorageKey) ?? new TreeAttribute(), world);
    }

    public override void GetBlockInfo(IPlayer player, StringBuilder info)
    {
        info.AppendLine(Lang.Get("hephtech:furnace-fire", (int)heat, fuel?.StackSize ?? 0));
        for (int i = 0; i < bays.Length; i++)
            info.AppendLine(Lang.Get("hephtech:furnace-bay", i + 1, bays[i].Crucible.Itemstack?.GetName() ?? "—",
                bays[i].Slots.Sum(slot => slot.StackSize), bays[i].Mold?.GetName() ?? "—"));
        info.AppendLine(Lang.Get("hephtech:furnace-" + (MoltenIron.HasBellows(Api.World.BlockAccessor, Pos) ? "bellows" : "no-bellows") +
            (MoltenIron.HasMoltenFurnace(Api.World) ? "-retrotale" : "")));
        info.AppendLine(Lang.Get("hephtech:furnace-help"));
    }
}
