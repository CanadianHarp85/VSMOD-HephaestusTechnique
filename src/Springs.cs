using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

/// <summary>
/// A cast spring is brittle until it has been tempered three times: heated into its tempering range and left to cool in the air.
/// Going above the range or cooling it in water wastes that round.
/// </summary>
public sealed class Tempering(CollectibleObject spring) : CollectibleBehavior(spring)
{
    internal const int Needed = 3;
    /// <summary>Set on finished springs. Recipes ask for it.</summary>
    internal const string Done = "tempered";
    private const string Count = "temperings", State = "temperingState", Last = "temperingLast";
    private const float Settled = 200;
    // Air needs about an hour or more for this, water a few seconds.
    private const double SlowHours = .5;
    private float lowest, highest;

    internal static bool IsFinished(ItemStack? stack) => stack?.Attributes.GetBool(Done) == true;
    internal static bool IsSpring(ItemStack? stack) => stack?.Collectible.GetCollectibleBehavior(typeof(Tempering), false) != null;

    public override void Initialize(JsonObject properties)
    {
        base.Initialize(properties);
        lowest = properties["lowest"].AsFloat(550);
        highest = properties["highest"].AsFloat(700);
    }

    public override void SetTemperature(IWorldAccessor world, ItemStack stack, float temperature, bool delayCooldown, ref EnumHandling handling) =>
        Follow(world, stack, temperature, true);

    public override void AfterGetTemperature(IWorldAccessor world, ItemStack stack, float temperature, ref EnumHandling handling) =>
        Follow(world, stack, temperature, false);

    private void Follow(IWorldAccessor world, ItemStack? stack, float temperature, bool heated)
    {
        if (stack == null || IsFinished(stack)) return;
        var attributes = stack.Attributes;
        string? state = attributes.GetString(State);
        if (temperature > highest)
        {
            if (heated && state != "over") attributes.SetString(State, "over");
        }
        else if (temperature >= lowest)
        {
            if (heated && state == null) attributes.SetString(State, state = "ready");
            if (state == "ready") attributes.SetDouble(Last, world.Calendar.TotalHours);
        }
        else if (temperature <= Settled && state != null)
        {
            bool slow = state == "ready" && world.Calendar.TotalHours - attributes.GetDouble(Last, double.MaxValue) >= SlowHours;
            attributes.RemoveAttribute(State);
            attributes.RemoveAttribute(Last);
            if (!slow) return;
            int count = attributes.GetInt(Count) + 1;
            if (count < Needed) attributes.SetInt(Count, count);
            else
            {
                attributes.RemoveAttribute(Count);
                attributes.SetBool(Done, true);
            }
        }
    }

    public override void GetHeldItemName(StringBuilder name, ItemStack stack)
    {
        if (!IsFinished(stack)) name.Append(' ').Append(Lang.Get("hephtech:spring-untempered"));
    }

    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder info, IWorldAccessor world, bool debug)
    {
        if (slot.Itemstack is not { } stack) return;
        if (IsFinished(stack))
        {
            info.AppendLine(Lang.Get("hephtech:spring-finished"));
            return;
        }
        info.AppendLine(Lang.Get("hephtech:spring-progress", stack.Attributes.GetInt(Count), Needed));
        info.AppendLine(stack.Attributes.GetString(State) switch
        {
            "ready" => Lang.Get("hephtech:spring-ready"),
            "over" => Lang.Get("hephtech:spring-over"),
            _ => Lang.Get("hephtech:spring-howto", lowest, highest)
        });
    }
}

/// <summary>Sits on every door and trapdoor in the game and closes it again once somebody has fitted a spring.</summary>
public sealed class DoorSpring(BlockEntity door) : BlockEntityBehavior(door), IInteractable
{
    internal const string Name = "HephTechDoorSpring";
    private const float OpenSeconds = 3;
    private ItemStack? spring;
    private float open;
    private long listener;

    /// <summary>Doors of other mods count too, as long as they use the game's own door behavior.</summary>
    internal static void AddToDoors(ICoreAPI api)
    {
        foreach (var block in api.World.Blocks)
        {
            if (block?.Code == null || block.BlockEntityBehaviors is not { Length: > 0 } parts || parts.Any(part => part.Name == Name) ||
                !parts.Any(part => part.Name is "Door" or "TrapDoor")) continue;
            // Before the door itself, so that a click with a spring does not open it.
            block.BlockEntityBehaviors = [new BlockEntityBehaviorType { Name = Name }, .. parts];
        }
    }

    private BEBehaviorDoor? Door => Blockentity.GetBehavior<BEBehaviorDoor>();
    private BEBehaviorTrapDoor? TrapDoor => Blockentity.GetBehavior<BEBehaviorTrapDoor>();

    public override void Initialize(ICoreAPI api, JsonObject properties)
    {
        base.Initialize(api, properties);
        Listen();
    }

    private void Listen()
    {
        if (Api?.Side != EnumAppSide.Server || spring != null == (listener != 0)) return;
        if (spring != null) listener = Blockentity.RegisterGameTickListener(Tick, 250);
        else
        {
            Blockentity.UnregisterGameTickListener(listener);
            listener = 0;
        }
    }

    private void Tick(float dt)
    {
        var door = Door;
        var trapDoor = door == null ? TrapDoor : null;
        if (door?.Opened != true && trapDoor?.Opened != true)
        {
            open = 0;
            return;
        }
        if ((open += dt) < OpenSeconds || Occupied(door)) return;
        open = 0;
        if (door != null) door.ToggleDoorState(null, false);
        else trapDoor!.ToggleDoorState(null, false);
    }

    /// <summary>Nobody gets a door shut on them.</summary>
    private bool Occupied(BEBehaviorDoor? door)
    {
        List<BlockPos> cells = [];
        if (door == null) cells.Add(Pos);
        else door.doorBh.IterateOverEach(Pos, door.RotateYRad, door.InvertHandles, cell => { cells.Add(cell.Copy()); return true; });
        return cells.Any(cell => Api.World.GetEntitiesAround(new Vec3d(cell.X + .5, cell.InternalY + .5, cell.Z + .5), 2, 3,
            entity => entity is EntityAgent { Alive: true } && Overlaps(entity, cell)).Length > 0);
    }

    private static bool Overlaps(Entity entity, BlockPos cell)
    {
        var box = entity.CollisionBox;
        double x = entity.Pos.X, y = entity.Pos.InternalY, z = entity.Pos.Z;
        return x + box.X2 > cell.X && x + box.X1 < cell.X + 1 && z + box.Z2 > cell.Z && z + box.Z1 < cell.Z + 1 &&
            y + box.Y2 > cell.InternalY && y + box.Y1 < cell.InternalY + 1;
    }

    public bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection sel, ref EnumHandling handling)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot;
        bool fit = Tempering.IsSpring(hand?.Itemstack);
        bool remove = spring != null && hand?.Itemstack?.Collectible.Tool == EnumTool.Hammer && player.Entity.Controls.ShiftKey;
        if (!fit && !remove) return true;
        handling = EnumHandling.PreventSubsequent;
        if (world.Side != EnumAppSide.Server || !world.Claims.TryAccess(player, Pos, EnumBlockAccessFlags.Use)) return true;
        if (fit)
        {
            string? problem = spring != null ? "spring-taken" : !Tempering.IsFinished(hand!.Itemstack) ? "spring-unfinished"
                : Block.Attributes?["breakOnTriggerChance"].AsFloat() > 0 ? "spring-flimsy" : null;
            if (problem != null)
            {
                (player as IServerPlayer)?.SendIngameError("hephtech-spring", Lang.Get("hephtech:" + problem));
                return true;
            }
            spring = hand!.TakeOut(1);
            hand.MarkDirty();
        }
        else
        {
            if (!player.InventoryManager.TryGiveItemstack(spring, true))
                world.SpawnItemEntity(spring, Pos.ToVec3d().Add(.5, .5, .5));
            spring = null;
        }
        open = 0;
        Listen();
        Blockentity.MarkDirty(true);
        world.PlaySoundAt(new AssetLocation("game:sounds/block/ingot"), Pos.X + .5, Pos.InternalY + .5, Pos.Z + .5);
        return true;
    }

    public override void OnBlockRemoved()
    {
        base.OnBlockRemoved();
        if (Api?.Side == EnumAppSide.Server && spring != null) Api.World.SpawnItemEntity(spring, new Vec3d(Pos.X + .5, Pos.InternalY + .5, Pos.Z + .5));
        spring = null;
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        if (spring != null) tree.SetItemstack("hephtechSpring", spring);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        spring = tree.GetItemstack("hephtechSpring") is { } saved && saved.ResolveBlockOrItem(world) ? saved : null;
        Listen();
    }

    public override void GetBlockInfo(IPlayer player, StringBuilder info)
    {
        if (spring != null) info.AppendLine(Lang.Get("hephtech:spring-fitted", spring.GetName()));
    }

    /// <summary>Stands the coil in the corner the door turns around, so it looks right open and closed.</summary>
    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
    {
        if (spring == null || Door is not { } door || Api is not ICoreClientAPI client || Block.CollisionBoxes is not { Length: > 0 } boxes ||
            client.World.GetBlock(new AssetLocation("hephtech", $"doorspring-{spring.Collectible.Variant["metal"]}")) is not { } coil) return false;
        var middle = new Vec3d(.5, .5, .5);
        var closed = boxes[0].RotatedCopy(0, door.RotateYRad * GameMath.RAD2DEG, 0, middle);
        var opened = closed.RotatedCopy(0, door.InvertHandles ? 90 : -90, 0, middle);
        float x = Math.Max(closed.X1, opened.X1) + Math.Min(closed.X2, opened.X2) > 1 ? 1 : -1;
        float z = Math.Max(closed.Z1, opened.Z1) + Math.Min(closed.Z2, opened.Z2) > 1 ? 1 : -1;
        float away = .5f - Math.Min(closed.X2 - closed.X1, closed.Z2 - closed.Z1) - .07f;
        mesher.AddMeshData(client.TesselatorManager.GetDefaultBlockMesh(coil).Clone().Translate(x * away, 0, z * away));
        return false;
    }
}
