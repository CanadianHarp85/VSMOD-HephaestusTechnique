using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

/// <summary>Two jaws, a plate and a spring. The block variants are the look: closed, open and baited.</summary>
public sealed class BearTrapBlock : Block
{
    internal const float OpenSeconds = 1.5f, FreeSeconds = 3;
    private WorldInteraction[] closedHelp = [], openHelp = [], holdingHelp = [];

    internal bool IsOpen => Variant["state"] != "closed";

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        // Sneaking with food in hand has to reach the trap instead of the mouth.
        PlacedPriorityInteract = true;
        WorldInteraction Help(string text, string? key) => new() { ActionLangCode = "hephtech:beartrap-help-" + text, MouseButton = EnumMouseButton.Right, HotKeyCode = key };
        closedHelp = [Help("open", "shift")];
        openHelp = [Help("bait", "shift"), Help("close", "shift")];
        holdingHelp = [Help("free", null)];
    }

    private static BearTrapEntity? At(IWorldAccessor world, BlockSelection? sel) =>
        sel == null ? null : world.BlockAccessor.GetBlockEntity(sel.Position) as BearTrapEntity;

    public override bool CanPlaceBlock(IWorldAccessor world, IPlayer player, BlockSelection sel, ref string failure)
    {
        if (!Grounded(world, sel.Position))
        {
            failure = "requiresolidground";
            return false;
        }
        return base.CanPlaceBlock(world, player, sel, ref failure);
    }

    private static bool Grounded(IWorldAccessor world, BlockPos pos)
    {
        var below = pos.DownCopy();
        return world.BlockAccessor.GetBlock(below).CanAttachBlockAt(world.BlockAccessor, world.GetBlock(0), below, BlockFacing.UP);
    }

    public override void OnNeighbourBlockChange(IWorldAccessor world, BlockPos pos, BlockPos from)
    {
        base.OnNeighbourBlockChange(world, pos, from);
        if (world.Side == EnumAppSide.Server && !Grounded(world, pos)) world.BlockAccessor.BreakBlock(pos, null);
    }

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection sel)
    {
        if (At(world, sel) is not { } trap || !world.Claims.TryAccess(player, sel.Position, EnumBlockAccessFlags.Use)) return false;
        if (trap.IsHolding) return true;
        if (!IsOpen) return player.Entity.Controls.ShiftKey;
        if (world.Side == EnumAppSide.Server)
        {
            if (player.Entity.Controls.ShiftKey) trap.Tend(player);
            else trap.Snap(player.Entity);
        }
        return true;
    }

    public override bool OnBlockInteractStep(float seconds, IWorldAccessor world, IPlayer player, BlockSelection sel)
    {
        if (At(world, sel) is not { } trap || IsOpen) return false;
        bool freeing = trap.IsHolding;
        if (!freeing && !player.Entity.Controls.ShiftKey) return false;
        if (seconds < (freeing ? FreeSeconds : OpenSeconds)) return true;
        if (world.Side == EnumAppSide.Server)
        {
            if (freeing) trap.Release();
            else trap.Open();
        }
        return false;
    }

    public override bool OnBlockInteractCancel(float seconds, IWorldAccessor world, IPlayer player, BlockSelection sel, EnumItemUseCancelReason reason) => true;

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer player, float multiplier = 1)
    {
        if (world.BlockAccessor.GetBlockEntity(pos) is not BearTrapEntity trap) return base.GetDrops(world, pos, player, multiplier);
        return trap.Durability > 0 ? [trap.Pack()]
            : world.GetItem(new AssetLocation("game", $"metalbit-{Variant["metal"]}")) is { } bits ? [new ItemStack(bits, 45)] : [];
    }

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariant("state", "closed")));

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer player) =>
        (At(world, sel)?.IsHolding == true ? holdingHelp : IsOpen ? openHelp : closedHelp).Append(base.GetPlacedBlockInteractionHelp(world, sel, player));

    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder info, IWorldAccessor world, bool debug)
    {
        base.GetHeldItemInfo(slot, info, world, debug);
        info.AppendLine(Lang.Get("hephtech:beartrap-damage", Attributes["snapDamage"].AsFloat()));
    }
}

public sealed class BearTrapEntity : BlockEntity, IAnimalFoodSource
{
    private const float StruggleSeconds = 4, StruggleDamage = 1;
    private ItemStack? bait;
    private long held;
    private double heldX, heldZ;
    private float struggle, missing;

    internal int Durability { get; private set; }
    internal bool IsHolding => held != 0;
    private bool IsOpen => (Block as BearTrapBlock)?.IsOpen == true;

    public Vec3d Position => new(Pos.X + .5, Pos.InternalY + .1, Pos.Z + .5);
    public string Type => bait == null ? "nothing" : "food";

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        if (Durability <= 0) Durability = Block.GetMaxDurability(new ItemStack(Block));
        if (api.Side == EnumAppSide.Server)
        {
            RegisterGameTickListener(ServerTick, 50);
            api.ModLoader.GetModSystem<POIRegistry>().AddPOI(this);
        }
        else RegisterGameTickListener(ClientTick, 10);
    }

    public override void OnBlockPlaced(ItemStack? stack = null)
    {
        base.OnBlockPlaced(stack);
        if (stack != null) Durability = Math.Max(1, stack.Collectible.GetRemainingDurability(stack));
    }

    internal ItemStack Pack()
    {
        var stack = new ItemStack(Api.World.GetBlock(Block.CodeWithVariant("state", "closed")));
        if (Durability < stack.Collectible.GetMaxDurability(stack)) stack.Attributes.SetInt("durability", Durability);
        return stack;
    }

    // ---- Setting it ----

    private void Become(string state)
    {
        Api.World.BlockAccessor.ExchangeBlock(Api.World.GetBlock(Block.CodeWithVariant("state", state))!.Id, Pos);
        Block = Api.World.BlockAccessor.GetBlock(Pos);
        MarkDirty(true);
    }

    private void Sound(string sound, float volume = 1) =>
        Api.World.PlaySoundAt(new AssetLocation("game:sounds/" + sound), Pos.X + .5, Pos.InternalY + .2, Pos.Z + .5, null, true, 24, volume);

    internal void Open()
    {
        if (IsOpen || IsHolding) return;
        Become("open");
        Sound("block/ingot");
    }

    /// <summary>Sneaking: food goes in as bait, any other hand shuts the trap safely.</summary>
    internal void Tend(IPlayer player)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot;
        if (hand?.Itemstack is { } food && IsBait(player, food))
        {
            if (bait != null) return;
            bait = hand.TakeOut(1);
            hand.MarkDirty();
            Become("baited");
            Sound("player/build");
            return;
        }
        if (hand?.Empty == false)
        {
            (player as IServerPlayer)?.SendIngameError("hephtech-beartrap", Lang.Get("hephtech:beartrap-nobait"));
            return;
        }
        if (bait != null && !player.InventoryManager.TryGiveItemstack(bait, true)) Api.World.SpawnItemEntity(bait, Position);
        bait = null;
        Become("closed");
        Sound("block/ingot");
    }

    /// <summary>Raw meat is no food for people, so what it becomes in a meal and the tags animals go by count too.</summary>
    private bool IsBait(IPlayer player, ItemStack food) =>
        (food.Collectible.GetNutritionProperties(Api.World, food, player.Entity)?.FoodCategory.ToString() ??
            food.Collectible.Attributes?["nutritionPropsWhenInMeal"]["foodcategory"].AsString())?.ToLowerInvariant() is "protein" or "fruit" ||
        food.Collectible.Attributes?["foodTags"].AsArray<string>()?.Any(tag => tag is "meat" or "egg" or "fruit") == true;

    // ---- Going off ----

    internal static bool CanCatch(Entity entity) =>
        entity is EntityAgent { Alive: true, MountedOn: null } && entity.GetBehavior<EntityBehaviorHealth>() != null &&
        (entity as EntityPlayer)?.Player?.WorldData.CurrentGameMode != EnumGameMode.Spectator;

    private bool StandsOn(Entity entity)
    {
        double reach = .3 + Math.Min(1, (entity.CollisionBox.X2 - entity.CollisionBox.X1) * .3);
        double height = entity.Pos.InternalY - Pos.InternalY;
        return Math.Abs(entity.Pos.X - Pos.X - .5) < reach && Math.Abs(entity.Pos.Z - Pos.Z - .5) < reach && height is > -.5 and < .35;
    }

    private void ServerTick(float dt)
    {
        if (IsHolding) Hold(dt);
        else if (IsOpen && Api.World.GetEntitiesAround(Position, 2, 2, entity => CanCatch(entity) && StandsOn(entity)).FirstOrDefault() is { } victim)
            Snap(victim);
    }

    internal void Snap(Entity victim)
    {
        if (!IsOpen || !CanCatch(victim)) return;
        bait = null;
        held = victim.EntityId;
        heldX = victim.Pos.X;
        heldZ = victim.Pos.Z;
        struggle = missing = 0;
        Become("closed");
        Sound("effect/toolbreak");
        Sound("block/metaldoor");
        Hurt(victim, Block.Attributes["snapDamage"].AsFloat(8));
    }

    private void Hurt(Entity victim, float damage)
    {
        victim.ReceiveDamage(new DamageSource
        {
            Source = EnumDamageSource.Block, SourceBlock = Block, SourcePos = Position, Type = EnumDamageType.PiercingAttack,
            DamageTier = Block.Attributes["damageTier"].AsInt(3), KnockbackStrength = 0, IgnoreInvFrames = true
        }, damage);
        if (--Durability <= 0)
        {
            // Worn out: the trap bursts and lets go.
            held = 0;
            Sound("effect/toolbreak");
            Api.World.BlockAccessor.BreakBlock(Pos, null);
            return;
        }
        if (!victim.Alive) Release();
        MarkDirty();
    }

    private void Hold(float dt)
    {
        var victim = Api.World.GetEntityById(held);
        if (victim == null)
        {
            // It may only be in a chunk that is still loading.
            if ((missing += dt) > 10) Release();
            return;
        }
        missing = 0;
        double away = Math.Max(Math.Abs(victim.Pos.X - heldX), Math.Abs(victim.Pos.Z - heldZ));
        if (!victim.Alive || away > 4 || Math.Abs(victim.Pos.InternalY - Pos.InternalY) > 4)
        {
            Release();
            return;
        }
        // A player moves on their own computer, see ClientTick.
        if (victim is not EntityPlayer) Pin(victim);
        if ((struggle += dt) < StruggleSeconds) return;
        struggle = 0;
        Sound("block/ingot", .6f);
        Hurt(victim, StruggleDamage);
    }

    private void ClientTick(float dt)
    {
        if (IsHolding && (Api as ICoreClientAPI)?.World.Player?.Entity is { Alive: true } me && me.EntityId == held) Pin(me);
    }

    private void Pin(Entity victim)
    {
        var pos = victim.Pos;
        pos.X = heldX;
        pos.Z = heldZ;
        pos.Motion.X = pos.Motion.Z = 0;
        if (pos.Motion.Y > 0) pos.Motion.Y = 0;
    }

    internal void Release()
    {
        if (!IsHolding) return;
        held = 0;
        Sound("block/ingot");
        MarkDirty(true);
    }

    // ---- Bait ----

    public bool IsSuitableFor(Entity entity, CreatureDiet diet) =>
        bait != null && IsOpen && diet?.Matches(bait, true, .1f) == true && CanCatch(entity);

    public float ConsumeOnePortion(Entity entity)
    {
        Api.Event.EnqueueMainThreadTask(() => Snap(entity), "hephtech-beartrap");
        return 1;
    }

    // ---- Keeping it ----

    private void Forget()
    {
        if (Api?.Side == EnumAppSide.Server) Api.ModLoader.GetModSystem<POIRegistry>().RemovePOI(this);
    }

    public override void OnBlockBroken(IPlayer? player = null)
    {
        base.OnBlockBroken(player);
        if (Api.Side == EnumAppSide.Server && bait != null) Api.World.SpawnItemEntity(bait, Position);
        bait = null;
    }

    public override void OnBlockRemoved()
    {
        base.OnBlockRemoved();
        Forget();
    }

    public override void OnBlockUnloaded()
    {
        base.OnBlockUnloaded();
        Forget();
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetInt("durability", Durability);
        tree.SetLong("held", held);
        tree.SetDouble("heldX", heldX);
        tree.SetDouble("heldZ", heldZ);
        if (bait != null) tree.SetItemstack("bait", bait);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        Durability = tree.GetInt("durability");
        held = tree.GetLong("held");
        heldX = tree.GetDouble("heldX");
        heldZ = tree.GetDouble("heldZ");
        bait = tree.GetItemstack("bait") is { } saved && saved.ResolveBlockOrItem(world) ? saved : null;
    }

    public override void GetBlockInfo(IPlayer player, StringBuilder info)
    {
        base.GetBlockInfo(player, info);
        info.AppendLine(Lang.Get("hephtech:beartrap-durability", Durability, Block.GetMaxDurability(new ItemStack(Block))));
        if (bait != null) info.AppendLine(Lang.Get("hephtech:beartrap-bait", bait.GetName()));
        if (IsHolding && Api.World.GetEntityById(held) is { } victim) info.AppendLine(Lang.Get("hephtech:beartrap-holding", victim.GetName()));
    }
}
