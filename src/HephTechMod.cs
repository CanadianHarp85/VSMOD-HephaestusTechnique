using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

public sealed class HephTechMod : ModSystem
{
    internal const string Pommel = "hephtech-pommel";
    private static readonly string[] Techniques = ["pommel", "curvedblades", "otherworldly", "blocking", GreatSword.Technique, GreatAxe.Technique, ProngedSpears.Technique, TitanSmithing.Technique];
    private FittingRenderer? renderer;
    private WeaponFactors? factors;
    private readonly Harmony harmony = new("hephtech.smithing");

    public override void Start(ICoreAPI api)
    {
        api.RegisterItemClass("HephTechManual", typeof(SmithManual));
        api.RegisterItemClass("HephTechGreatSword", typeof(GreatSword));
        api.RegisterItemClass("HephTechGreatAxe", typeof(GreatAxe));
        api.RegisterBlockClass("HephTechReference", typeof(ReferenceBlock));
        api.RegisterBlockEntityClass("HephTechReference", typeof(ReferenceEntity));
        api.RegisterBlockClass("HephTechFinishingTable", typeof(FinishingTableBlock));
        api.RegisterBlockEntityClass("HephTechFinishingTable", typeof(FinishingTableEntity));
        api.RegisterBlockClass("HephTechHeatRack", typeof(HeatRackBlock));
        api.RegisterBlockEntityClass("HephTechHeatRack", typeof(HeatRackEntity));
        api.RegisterCollectibleBehaviorClass("HephTechTempering", typeof(Tempering));
        api.RegisterCollectibleBehaviorClass("HephTechCastMetal", typeof(CastMetal));
        api.RegisterBlockEntityBehaviorClass(DoorSpring.Name, typeof(DoorSpring));
        api.RegisterBlockClass("HephTechBearTrap", typeof(BearTrapBlock));
        api.RegisterBlockEntityClass("HephTechBearTrap", typeof(BearTrapEntity));
        api.RegisterBlockClass("HephTechSpikeWall", typeof(SpikeWallBlock));
        api.RegisterBlockEntityClass("HephTechSpikeWall", typeof(SpikeWallEntity));
        CauldronCooking.Patch(harmony);
        api.RegisterBlockClass("HephTechMetallurgyFurnace", typeof(MetallurgyFurnaceBlock));
        api.RegisterBlockEntityClass("HephTechMetallurgyFurnace", typeof(MetallurgyFurnaceEntity));
        api.RegisterItemClass("HephTechCrucibleShank", typeof(CrucibleShank));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockAnvil), nameof(BlockAnvil.OnBlockInteractStart)),
            prefix: Patch(nameof(BeforeAnvil)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.GetHeldItemInfo)),
            postfix: Patch(nameof(AddPommelInfo)));

        Refinement.Patch(harmony);
        MoltenIron.Patch(harmony);
        TitanSmithing.Patch(harmony);

        var spikes = api.ModLoader.GetModSystem("StabilitySpikes.StabilitySpikesMod");
        if (spikes?.GetType().Assembly.GetType("StabilitySpikes.HeldBeaconsAndRifts") is { } beacons)
        {
            HookBeacon(beacons, "IsBeacon", nameof(StablePommel));
            HookBeacon(beacons, "IsUnstableBeacon", nameof(UnstablePommel));
        }
    }

    public override void AssetsFinalize(ICoreAPI api)
    {
        DoorSpring.AddToDoors(api);
        if (api.Side != EnumAppSide.Server) return;
        SwordFittings.WeaponTag = api.CollectibleTagRegistry.CreateTagSet((IEnumerable<string>)["weapon"]);
        SwordFittings.RangedWeaponTag = api.CollectibleTagRegistry.CreateTagSet((IEnumerable<string>)["weapon-ranged"]);
    }

    public override void StartClientSide(ICoreClientAPI api)
    {
        renderer = new FittingRenderer(api);
        renderer.Start(harmony);
        _ = new OreGlimpse(api);
    }

    public override void StartServerSide(ICoreServerAPI api)
    {
        factors = new WeaponFactors(api, harmony);
        TwoHandedWeapon.Start(api, harmony);
        api.Event.DidBreakBlock += (player, blockId, selection) =>
        {
            Refinement.AfterBreak(player, api.World.Blocks[blockId]);
            if (selection?.Position is not { } pos ||
                api.World.Blocks[blockId].Code is not { Domain: "game", Path: "clutteredbookshelfwithlore" } ||
                api.World.Rand.Next(4) != 0) return;
            // Without Dirty Slime nobody could use the refinement book, so it stays out of the ruins.
            string[] found = api.World.GetItem(Refinement.Slime) is { IsMissing: false } ? [.. Techniques, Refinement.Technique] : Techniques;
            string code = found[api.World.Rand.Next(found.Length)];
            if (api.World.GetItem(new AssetLocation("hephtech", $"smithmanual-{code}")) is { } manual)
                api.World.SpawnItemEntity(new ItemStack(manual), pos.ToVec3d().Add(.5, .5, .5));
        };
    }

    private static HarmonyMethod Patch(string name) => new(typeof(HephTechMod), name);

    private void HookBeacon(Type beacons, string method, string postfix)
    {
        if (AccessTools.DeclaredMethod(beacons, method, [typeof(ItemSlot)]) is { ReturnType: { } result } target &&
            result == typeof(bool))
            harmony.Patch(target, postfix: Patch(postfix));
    }

    internal static string? BeaconPommel(ItemStack? stack) => stack?.Collectible.Code is
        { Domain: "stabilityspikes", Path: "stablebeacon" or "unstablebeacon" } code ? code.Path : null;

    private static void StablePommel(ItemSlot __0, ref bool __result) =>
        __result |= __0?.Itemstack?.Attributes.GetString(Pommel) == "stablebeacon";

    private static void UnstablePommel(ItemSlot __0, ref bool __result) =>
        __result |= __0?.Itemstack?.Attributes.GetString(Pommel) == "unstablebeacon";

    private static void AddPommelInfo(ItemSlot __0, System.Text.StringBuilder __1, IWorldAccessor __2)
    {
        if (__0?.Itemstack is not { } sword) return;
        SwordFittings.AppendTooltip(sword, __1, __2);
        string? pommel = sword.Attributes.GetString(Pommel);
        if (!string.IsNullOrEmpty(pommel))
            __1.AppendLine(Lang.Get($"hephtech:pommel-{pommel}"));
    }

    internal static ItemSlot? FindIngredient(IEnumerable<ItemSlot> slots,
        System.Func<ItemStack, bool> matches, System.Func<ItemStack, bool> ready)
    {
        ItemSlot? firstMatch = null;
        foreach (var slot in slots)
        {
            if (slot.Itemstack is not { } stack || !matches(stack)) continue;
            if (ready(stack)) return slot;
            firstMatch ??= slot;
        }
        return firstMatch;
    }

    private static bool BeforeAnvil(IWorldAccessor __0, IPlayer __1, BlockSelection __2, ref bool __result)
    {
        var world = __0;
        var player = __1;
        var pos = __2?.Position;
        var slot = player.InventoryManager.ActiveHotbarSlot;
        if (pos == null || !player.Entity.Controls.Sneak || slot.Itemstack is not { } held)
            return true;

        string? technique = null;
        string? product = null;
        ItemSlot? ingredient = null;
        int quantity = 1;
        bool pommel = false;
        var offhand = player.Entity.LeftHandItemSlot;
        var hotbar = player.InventoryManager.GetHotbarInventory();
        if ((held.Collectible.Tool == EnumTool.Sword || held.Collectible is GreatAxe) &&
            offhand?.Itemstack?.Collectible.Code is { Domain: "stabilityspikes", Path: "stablebeacon" or "unstablebeacon" })
        {
            technique = "pommel";
            ingredient = offhand;
            pommel = true;
        }
        else if (held.Collectible.Code is { Domain: "game", Path: "shield-crude" })
        {
            ingredient = FindIngredient(hotbar, stack =>
                stack.Collectible.Code is { Domain: "hephtech", Path: "metalstrip-iron" or "metalstrip-steel" },
                stack => stack.StackSize >= 4);
            if (ingredient != null)
            {
                technique = "blocking";
                quantity = 4;
                product = $"towershield-{ingredient.Itemstack!.Collectible.Variant["metal"]}";
            }
        }
        else if (FindPlate(ProngedSpears.IsHot)) { }
        else if (held.Collectible.Code is { Domain: "game", Path: "blade-falx-steel" } or
                 { Domain: "hephtech", Path: "blade-scimitar-steel" })
        {
            ingredient = FindIngredient(hotbar, stack => stack.Collectible.Code is
                { Domain: "game" or "standresolute", Path: "ingot-iridium" or "ingot-titanium" }, IsHot);
            if (ingredient != null)
            {
                technique = "otherworldly";
                string blade = held.Collectible.Code.Path.Contains("scimitar", StringComparison.Ordinal) ? "scimitar" : "falx";
                string metal = ingredient.Itemstack!.Collectible.Code.Path["ingot-".Length..];
                product = $"blade-{blade}-{metal}";
            }
            else if (held.Collectible.Code.Domain == "game")
            {
                ingredient = FindIngredient(hotbar, stack => stack.Collectible.Code is { Domain: "game", Path: "ingot-steel" }, IsHot);
                if (ingredient != null)
                {
                    technique = "curvedblades";
                    product = "blade-scimitar-steel";
                }
            }
        }

        else if (ProngedSpears.Next(held) is { } next && world.GetItem(new AssetLocation("hephtech", next.Product)) != null)
        {
            ingredient = FindIngredient(hotbar, stack => stack.Collectible.Code.Equals(next.Head), stack => ProngedSpears.IsHot(world, stack));
            if (ingredient != null)
            {
                technique = ProngedSpears.Technique;
                product = next.Product;
            }
        }

        // A cold plate only counts when nothing else can be made, so spare plates never get in the way.
        if (technique == null) FindPlate((_, _) => true);

        if (technique == null || ingredient?.Itemstack == null) return true;
        __result = true;
        if (world.Side != EnumAppSide.Server || !world.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use))
            return false;
        if (world.BlockAccessor.GetBlockEntity(pos) is not BlockEntityAnvil anvil || anvil.WorkItemStack != null)
            return Deny("empty-anvil");
        if (!HasReference(technique)) return false;
        if (product?.StartsWith("blade-scimitar-", StringComparison.Ordinal) == true &&
            technique != "curvedblades" && !HasReference("curvedblades")) return false;
        if (ingredient.StackSize < quantity) return Deny(technique == GreatAxe.Technique ? "missing-plates" : "missing-strips");
        if (technique is "curvedblades" or "otherworldly" && !IsHot(ingredient.Itemstack))
            return Deny("cold-metal");
        if (technique is ProngedSpears.Technique or GreatSword.Technique or GreatAxe.Technique &&
            ProngedSpears.Problem(world, anvil, player, ingredient.Itemstack) is { } flaw)
            return Deny(flaw);

        if (pommel)
        {
            if (held.Attributes.HasAttribute(Pommel) || SwordFittings.Installed(held, "pommel", world) != null)
                return Deny("has-pommel");
            held.Attributes.SetString(Pommel, ingredient.Itemstack.Collectible.Code.Path);
        }
        else
        {
            var result = world.GetItem(new AssetLocation("hephtech", product!));
            if (result == null) return false;
            var reforged = new ItemStack(result);
            if (technique != "blocking") reforged.Attributes = (ITreeAttribute)held.Attributes.Clone();
            if (technique == GreatAxe.Technique && held.Attributes.HasAttribute("durability"))
                // Axes last longer or shorter than Great Axes, so the wear carries over as a share.
                reforged.Attributes.SetInt("durability", Math.Max(1, (int)((long)result.GetMaxDurability(reforged) *
                    held.Collectible.GetRemainingDurability(held) / Math.Max(1, held.Collectible.GetMaxDurability(held)))));
            slot.Itemstack = reforged;
        }

        ingredient.TakeOut(quantity);
        ingredient.MarkDirty();
        slot.MarkDirty();
        world.PlaySoundAt(new AssetLocation("game:sounds/block/anvil"), player.Entity, null, false, 12, .65f);
        if (player is IServerPlayer server)
            server.SendMessage(GlobalConstants.GeneralChatGroup,
                Lang.Get("hephtech:finished", slot.Itemstack.GetName()), EnumChatType.Notification);
        return false;

        bool FindPlate(System.Func<IWorldAccessor, ItemStack, bool> usable)
        {
            var (recipe, needed) = GreatSword.Next(held) is { } sword ? (sword, 1) : GreatAxe.Next(held) is { } axe ? (axe, GreatAxe.Plates) : default;
            if (needed == 0 || world.GetItem(new AssetLocation("hephtech", recipe.Product)) == null) return false;
            var plate = FindIngredient(hotbar, stack => stack.Collectible.Code.Equals(recipe.Plate) && usable(world, stack), stack => stack.StackSize >= needed);
            if (plate == null) return false;
            technique = needed == 1 ? GreatSword.Technique : GreatAxe.Technique;
            product = recipe.Product;
            ingredient = plate;
            quantity = needed;
            return true;
        }

        bool IsHot(ItemStack stack) => stack.Collectible.GetTemperature(world, stack) >= 800;

        bool HasReference(string required)
        {
            if (!SmithManual.HasLearned(player.Entity, required)) return Deny($"learn-{required}");
            return ReferenceEntity.HasManualNear(world, player, pos, required) || Deny($"missing-reference-{required}");
        }

        bool Deny(string code)
        {
            if (player is IServerPlayer server) server.SendIngameError("hephtech-technique", Lang.Get($"hephtech:{code}"));
            return false;
        }
    }
    public override void Dispose()
    {
        renderer?.Dispose();
        factors?.Dispose();
        harmony.UnpatchAll(harmony.Id);
    }
}
