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

/// <summary>
/// Palisade stakes on a hinge behind a tripwire. The variants are what tips them, whether they are up or set, and where they point.
/// Walls side by side that point the same way work as one.
/// </summary>
public sealed class SpikeWallBlock : Block
{
    internal const float SetSeconds = 1.5f;
    private WorldInteraction[] upHelp = [], setHelp = [];

    internal bool IsSet => Variant["state"] == "set";
    internal BlockFacing Front => BlockFacing.FromCode(Variant["side"]);
    private string Material => Variant["material"];

    public override void OnLoaded(ICoreAPI api)
    {
        base.OnLoaded(api);
        PlacedPriorityInteract = true;
        WorldInteraction Help(string text, string? key) => new() { ActionLangCode = "hephtech:spikewall-help-" + text, MouseButton = EnumMouseButton.Right, HotKeyCode = key };
        upHelp = [Help("set", "shift"), Help("spring", null)];
        setHelp = [Help("raise", "shift"), Help("spring", null)];
    }

    /// <summary>Two blows with a spear of the same material, whatever that spear does in this game. There is no wooden spear, so that one is made up.</summary>
    internal float Damage(IWorldAccessor world) => 2 * (Spear(world) is { } spear ? spear.GetAttackPower(new ItemStack(spear)) : Attributes["spearDamage"].AsFloat(1.75f));
    internal int Tier(IWorldAccessor world) => Spear(world)?.Attributes?["damageTier"].AsInt() ?? 0;
    private Item? Spear(IWorldAccessor world) => world.GetItem(new AssetLocation("game", "spear-generic-" + Material));

    private static SpikeWallEntity? At(IWorldAccessor world, BlockSelection? sel) =>
        sel == null ? null : world.BlockAccessor.GetBlockEntity(sel.Position) as SpikeWallEntity;

    private static bool Grounded(IWorldAccessor world, BlockPos pos)
    {
        var below = pos.DownCopy();
        return world.BlockAccessor.GetBlock(below).CanAttachBlockAt(world.BlockAccessor, world.GetBlock(0), below, BlockFacing.UP);
    }

    public override bool CanPlaceBlock(IWorldAccessor world, IPlayer player, BlockSelection sel, ref string failure)
    {
        if (!Grounded(world, sel.Position))
        {
            failure = "requiresolidground";
            return false;
        }
        return base.CanPlaceBlock(world, player, sel, ref failure);
    }

    /// <summary>The spikes point the way the builder looks.</summary>
    public override bool DoPlaceBlock(IWorldAccessor world, IPlayer player, BlockSelection sel, ItemStack stack)
    {
        var front = BlockFacing.HorizontalFromYaw(player.Entity.Pos.Yaw);
        var block = world.GetBlock(CodeWithVariants(["state", "side"], ["up", front.Code])) ?? this;
        world.BlockAccessor.SetBlock(block.BlockId, sel.Position, stack);
        return true;
    }

    public override void OnNeighbourBlockChange(IWorldAccessor world, BlockPos pos, BlockPos from)
    {
        base.OnNeighbourBlockChange(world, pos, from);
        if (world.Side == EnumAppSide.Server && !Grounded(world, pos)) world.BlockAccessor.BreakBlock(pos, null);
    }

    public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer player, BlockSelection sel)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot?.Itemstack;
        // Another wall goes next to this one.
        if (hand?.Block is SpikeWallBlock || At(world, sel) is not { } wall || !world.Claims.TryAccess(player, sel.Position, EnumBlockAccessFlags.Use)) return false;
        bool sneaking = player.Entity.Controls.ShiftKey, server = world.Side == EnumAppSide.Server;
        if (Tempering.IsSpring(hand))
        {
            if (server) wall.Fit(player);
            return true;
        }
        if (sneaking && wall.HasSpring && hand?.Collectible.Tool == EnumTool.Hammer)
        {
            if (server) wall.TakeSpring(player);
            return true;
        }
        if (!IsSet) return sneaking;
        if (server)
        {
            if (!sneaking) wall.Fire();
            else if (hand == null) wall.Raise();
            else (player as IServerPlayer)?.SendIngameError("hephtech-spikewall", Lang.Get("hephtech:spikewall-emptyhand"));
        }
        return true;
    }

    public override bool OnBlockInteractStep(float seconds, IWorldAccessor world, IPlayer player, BlockSelection sel)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot?.Itemstack;
        if (IsSet || !player.Entity.Controls.ShiftKey || Tempering.IsSpring(hand) || At(world, sel) is not { } wall) return false;
        if (seconds < SetSeconds) return true;
        if (world.Side == EnumAppSide.Server) wall.Set(player.Entity);
        return false;
    }

    public override bool OnBlockInteractCancel(float seconds, IWorldAccessor world, IPlayer player, BlockSelection sel, EnumItemUseCancelReason reason) => true;

    public override ItemStack[] GetDrops(IWorldAccessor world, BlockPos pos, IPlayer player, float multiplier = 1)
    {
        if (world.BlockAccessor.GetBlockEntity(pos) is not SpikeWallEntity wall) return [OnPickBlock(world, pos)];
        if (wall.Durability > 0) return [wall.Pack()];
        return world.GetItem(new AssetLocation("game", "metalbit-" + Material)) is { } bits ? [new ItemStack(bits, 10)]
            : world.GetItem(new AssetLocation("game", "stick")) is { } stick ? [new ItemStack(stick, 3)] : [];
    }

    public override ItemStack OnPickBlock(IWorldAccessor world, BlockPos pos) => new(world.GetBlock(CodeWithVariants(["state", "side"], ["up", "north"])));

    public override WorldInteraction[] GetPlacedBlockInteractionHelp(IWorldAccessor world, BlockSelection sel, IPlayer player) =>
        (IsSet ? setHelp : upHelp).Append(base.GetPlacedBlockInteractionHelp(world, sel, player));

    internal string DamageText(IWorldAccessor world) => Lang.Get("hephtech:spikewall-damage", Math.Round(Damage(world), 2), Lang.Get("hephtech:spikewall-material-" + Material));

    public override void GetHeldItemInfo(ItemSlot slot, StringBuilder info, IWorldAccessor world, bool debug)
    {
        base.GetHeldItemInfo(slot, info, world, debug);
        info.AppendLine(DamageText(world));
    }
}

public sealed class SpikeWallEntity : BlockEntity
{
    private const int Longest = 16;
    // How far the wire and the risen spikes reach from the middle of the block, and how high.
    private const double WireReach = 1.25, SpikeReach = 1.6, WireHeight = .9, SpikeHeight = 2;
    private const double SmallestHeight = .25; // Chicks, grubs and butterflies pass.
    private const float ResetSeconds = 8;
    private ItemStack? spring;
    private long setter;
    private float clear;

    internal int Durability { get; private set; }
    internal bool HasSpring => spring != null;
    private SpikeWallBlock? Wall => Block as SpikeWallBlock;
    private bool IsSet => Wall?.IsSet == true;
    private Vec3d Middle => new(Pos.X + .5, Pos.InternalY + .5, Pos.Z + .5);

    public override void Initialize(ICoreAPI api)
    {
        base.Initialize(api);
        if (Durability <= 0) Durability = Block.GetMaxDurability(new ItemStack(Block));
        if (api.Side == EnumAppSide.Server) RegisterGameTickListener(Tick, 50);
    }

    public override void OnBlockPlaced(ItemStack? stack = null)
    {
        base.OnBlockPlaced(stack);
        if (stack != null) Durability = Math.Max(1, stack.Collectible.GetRemainingDurability(stack));
    }

    internal ItemStack Pack()
    {
        var stack = Block.OnPickBlock(Api.World, Pos);
        if (Durability < stack.Collectible.GetMaxDurability(stack)) stack.Attributes.SetInt("durability", Durability);
        return stack;
    }

    /// <summary>This wall and its neighbours on both sides, as long as they point the same way.</summary>
    private List<SpikeWallEntity> Row()
    {
        List<SpikeWallEntity> row = [this];
        if (Wall is not { } wall) return row;
        foreach (var way in (BlockFacing[])[wall.Front.GetCW(), wall.Front.GetCCW()])
        {
            var pos = Pos.AddCopy(way);
            while (row.Count < Longest && Api.World.BlockAccessor.GetBlockEntity(pos) is SpikeWallEntity next && next.Wall?.Front == wall.Front)
            {
                row.Add(next);
                pos = pos.AddCopy(way);
            }
        }
        return row;
    }

    private void Become(string state)
    {
        Api.World.BlockAccessor.ExchangeBlock(Api.World.GetBlock(Block.CodeWithVariant("state", state))!.Id, Pos);
        Block = Api.World.BlockAccessor.GetBlock(Pos);
        clear = 0;
        MarkDirty(true);
    }

    private void Sound(string sound, float volume = 1) =>
        Api.World.PlaySoundAt(new AssetLocation("game:sounds/" + sound), Pos.X + .5, Pos.InternalY + .5, Pos.Z + .5, null, true, 24, volume);

    // ---- Setting it ----

    internal void Set(Entity by)
    {
        foreach (var wall in Row().Where(wall => !wall.IsSet))
        {
            wall.setter = by.EntityId;
            wall.Become("set");
        }
        Sound("effect/ropestretch");
        Sound("block/planks", .6f);
    }

    internal void Raise()
    {
        foreach (var wall in Row().Where(wall => wall.IsSet)) wall.Become("up");
        Sound("block/planks");
    }

    internal void Fit(IPlayer player)
    {
        var hand = player.InventoryManager.ActiveHotbarSlot;
        string? problem = spring != null ? "spikewall-springtaken" : !Tempering.IsFinished(hand.Itemstack) ? "spring-unfinished" : null;
        if (problem != null)
        {
            (player as IServerPlayer)?.SendIngameError("hephtech-spikewall", Lang.Get("hephtech:" + problem));
            return;
        }
        spring = hand.TakeOut(1);
        hand.MarkDirty();
        clear = 0;
        Sound("block/ingot");
        MarkDirty(true);
    }

    internal void TakeSpring(IPlayer player)
    {
        if (spring != null && !player.InventoryManager.TryGiveItemstack(spring, true)) Api.World.SpawnItemEntity(spring, Middle);
        spring = null;
        Sound("block/ingot");
        MarkDirty(true);
    }

    // ---- Going off ----

    private static bool CanHit(Entity entity) =>
        entity is EntityAgent { Alive: true } && entity.CollisionBox.Y2 - entity.CollisionBox.Y1 >= SmallestHeight && entity.GetBehavior<EntityBehaviorHealth>() != null &&
        (entity as EntityPlayer)?.Player?.WorldData.CurrentGameMode != EnumGameMode.Spectator;

    /// <summary>How far the entity is from the middle of this wall sideways, or nothing if it is out of reach.</summary>
    private double? Reaches(Entity entity, double reach, double height)
    {
        if (Wall?.Front.Normalf is not { } front) return null;
        double x = entity.Pos.X - Pos.X - .5, z = entity.Pos.Z - Pos.Z - .5, y = entity.Pos.InternalY - Pos.InternalY;
        double half = (entity.CollisionBox.X2 - entity.CollisionBox.X1) / 2;
        double ahead = x * front.X + z * front.Z, aside = Math.Abs(x * front.Z - z * front.X);
        return ahead + half > -.5 && ahead - half < reach && aside - half < .5 && y > -.5 && y < height ? aside : null;
    }

    private Entity[] Within(double reach, double height) =>
        Api.World.GetEntitiesAround(Middle, 5, 3, entity => CanHit(entity) && Reaches(entity, reach, height) != null);

    private void Tick(float dt)
    {
        if (!IsSet)
        {
            if (spring == null) return;
            clear = Within(SpikeReach, SpikeHeight).Length > 0 ? 0 : clear + dt;
            if (clear < ResetSeconds) return;
            setter = 0;
            Become("set");
            Sound("effect/ropestretch", .7f);
            return;
        }
        if (setter != 0 && (Api.World.GetEntityById(setter) is not { } builder || Row().All(wall => wall.Reaches(builder, SpikeReach, SpikeHeight) == null))) setter = 0;
        if (Within(WireReach, WireHeight).Any(entity => entity.EntityId != setter)) Fire();
    }

    /// <summary>The whole row goes off. Everyone in reach is hit once, by the wall they are closest to.</summary>
    internal void Fire()
    {
        var row = Row().Where(wall => wall.IsSet).ToList();
        if (row.Count == 0) return;
        Dictionary<Entity, (SpikeWallEntity Wall, double Aside)> hits = [];
        foreach (var wall in row)
            foreach (var entity in wall.Within(SpikeReach, SpikeHeight))
            {
                double aside = wall.Reaches(entity, SpikeReach, SpikeHeight)!.Value;
                if (!hits.TryGetValue(entity, out var best) || aside < best.Aside) hits[entity] = (wall, aside);
            }
        foreach (var wall in row) wall.Become("up");
        Sound("effect/roperip");
        Sound("effect/swoosh");
        Sound("block/planks");
        foreach (var (victim, hit) in hits) hit.Wall.Strike(victim);
        foreach (var wall in row) wall.CheckWear();
    }

    private void Strike(Entity victim)
    {
        var front = Wall!.Front.Normalf;
        victim.ReceiveDamage(new DamageSource
        {
            // From behind the wall, so that the blow throws its victim back.
            Source = EnumDamageSource.Block, SourceBlock = Block, SourcePos = Middle.Add(-front.X, 0, -front.Z), Type = EnumDamageType.PiercingAttack,
            DamageTier = Wall.Tier(Api.World), KnockbackStrength = .8f, IgnoreInvFrames = true
        }, Wall.Damage(Api.World));
        Durability--;
        MarkDirty();
    }

    private void CheckWear()
    {
        if (Durability > 0) return;
        Sound("effect/toolbreak");
        Api.World.BlockAccessor.BreakBlock(Pos, null);
    }

    // ---- Keeping it ----

    public override void OnBlockBroken(IPlayer? player = null)
    {
        base.OnBlockBroken(player);
        if (Api.Side == EnumAppSide.Server && spring != null) Api.World.SpawnItemEntity(spring, Middle);
        spring = null;
    }

    public override void ToTreeAttributes(ITreeAttribute tree)
    {
        base.ToTreeAttributes(tree);
        tree.SetInt("durability", Durability);
        if (spring != null) tree.SetItemstack("spring", spring);
    }

    public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor world)
    {
        base.FromTreeAttributes(tree, world);
        Durability = tree.GetInt("durability");
        spring = tree.GetItemstack("spring") is { } saved && saved.ResolveBlockOrItem(world) ? saved : null;
    }

    public override void GetBlockInfo(IPlayer player, StringBuilder info)
    {
        base.GetBlockInfo(player, info);
        if (Wall is { } wall) info.AppendLine(wall.DamageText(Api.World));
        info.AppendLine(Lang.Get("hephtech:beartrap-durability", Durability, Block.GetMaxDurability(new ItemStack(Block))));
        info.AppendLine(spring != null ? Lang.Get("hephtech:spikewall-spring", spring.GetName()) : Lang.Get("hephtech:spikewall-nospring"));
    }

    /// <summary>The coil lies around the hinge.</summary>
    public override bool OnTesselation(ITerrainMeshPool mesher, ITesselatorAPI tesselator)
    {
        if (spring == null || Wall is not { } wall || Api is not ICoreClientAPI client ||
            client.World.GetBlock(new AssetLocation("hephtech", $"doorspring-{spring.Collectible.Variant["metal"]}")) is not { } coil) return false;
        var middle = new Vec3f(.5f, .5f, .5f);
        mesher.AddMeshData(client.TesselatorManager.GetDefaultBlockMesh(coil).Clone()
            .Rotate(middle, 0, 0, GameMath.PIHALF).Scale(middle, 1, 3, 3).Translate(0, -.43f, .31f)
            .Rotate(middle, 0, wall.Shape.rotateY * GameMath.DEG2RAD, 0));
        return false;
    }
}
