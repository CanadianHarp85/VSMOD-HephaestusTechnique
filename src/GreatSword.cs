using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Common.Entities;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;
using Vintagestory.API.Server;

namespace HephaestusTechnique;

/// <summary>A sword for both hands. A beacon on its pommel makes it Stable or Unstable.</summary>
public sealed class GreatSword : TwoHandedWeapon
{
    internal const string Technique = "greatsword";

    /// <summary>
    /// The Great Sword a held falx turns into, and the hot plate it takes. The game has no copper or bronze falx since 1.23, it turned
    /// them into kopides, so in those metals the kopis takes its place.
    /// </summary>
    internal static (string Product, AssetLocation Plate)? Next(ItemStack held)
    {
        string? metal = held.Collectible.Code is { Domain: "game" or "hephtech" } code &&
            (code.Path.StartsWith("blade-falx-", StringComparison.Ordinal) || code.Path.StartsWith("blade-kopis-", StringComparison.Ordinal) &&
            held.Collectible.Variant["metal"] is "copper" or "tinbronze" or "bismuthbronze" or "blackbronze") ? held.Collectible.Variant["metal"] : null;
        return metal == null ? null : ($"blade-greatsword-{metal}", new AssetLocation("game", $"metalplate-{metal}"));
    }
}

/// <summary>A weapon that only strikes with an empty off hand. A beacon on its pommel turns it against rust or Resolute creatures.</summary>
public abstract class TwoHandedWeapon : Item
{
    private static TagSetFast rust;
    private static System.Func<AssetLocation, bool>? isResolute;

    private float OppositeBonus => Variant["metal"] == "titanium" ? 2 : 3;

    public override string GetHeldItemName(ItemStack stack)
    {
        string name = base.GetHeldItemName(stack);
        return stack.Attributes.GetString(HephTechMod.Pommel) switch
        {
            "stablebeacon" => Lang.Get("hephtech:stable-weapon", name),
            "unstablebeacon" => Lang.Get("hephtech:unstable-weapon", name),
            _ => name
        };
    }

    public override void GetHeldItemInfo(ItemSlot slot, System.Text.StringBuilder info, IWorldAccessor world, bool debug)
    {
        base.GetHeldItemInfo(slot, info, world, debug);
        info.AppendLine(Lang.Get("hephtech:two-handed"));
        if (slot.Itemstack?.Attributes.GetString(HephTechMod.Pommel) is "stablebeacon" or "unstablebeacon")
            info.AppendLine(Lang.Get($"hephtech:greatsword-{slot.Itemstack.Attributes.GetString(HephTechMod.Pommel)}", OppositeBonus));
    }

    private static bool HandsFull(EntityAgent holder) => holder.LeftHandItemSlot is { Empty: false };

    public override void OnHeldAttackStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel,
        ref EnumHandHandling handling)
    {
        if (HandsFull(byEntity))
        {
            (api as ICoreClientAPI)?.TriggerIngameError(this, "two-handed", Lang.Get("hephtech:two-handed-full"));
            handling = EnumHandHandling.PreventDefault;
            return;
        }
        base.OnHeldAttackStart(slot, byEntity, blockSel, entitySel, ref handling);
    }

    internal static void Start(ICoreServerAPI api, Harmony harmony)
    {
        api.Event.ServerRunPhase(EnumServerRunPhase.RunGame, () =>
            rust = api.EntityTagRegistry.CreateTagSet((IEnumerable<string>)["rust-creature"]));

        // Stability Spikes keeps the list of creatures its Instability Spear is made for.
        isResolute = null;
        var spikes = api.ModLoader.GetModSystem("StabilitySpikes.StabilitySpikesMod");
        if (spikes?.GetType().Assembly.GetType("StabilitySpikes.SpikeSpearCombat") is { } spears &&
            AccessTools.DeclaredMethod(spears, "IsResoluteTarget", [typeof(AssetLocation)]) is { IsStatic: true } method &&
            method.ReturnType == typeof(bool))
            isResolute = method.CreateDelegate<System.Func<AssetLocation, bool>>();
        else if (spikes != null)
            api.Logger.Warning("[hephtech] This version of Stability Spikes has no Instability Spear targets, so Unstable weapons get no bonus.");

        harmony.Patch(AccessTools.DeclaredMethod(typeof(Entity), nameof(Entity.ReceiveDamage)),
            prefix: new HarmonyMethod(typeof(TwoHandedWeapon), nameof(BeforeDamage)));
    }

    private static bool BeforeDamage(Entity __instance, DamageSource __0, ref float __1, ref bool __result)
    {
        if (__instance.World.Side != EnumAppSide.Server || __1 <= 0 || __0?.SourceEntity is not EntityPlayer player ||
            player == __instance || __0.Source != EnumDamageSource.Player ||
            __0.Type is not (EnumDamageType.BluntAttack or EnumDamageType.SlashingAttack or EnumDamageType.PiercingAttack or EnumDamageType.Tearing) ||
            player.Player?.InventoryManager?.ActiveHotbarSlot?.Itemstack is not { Collectible: TwoHandedWeapon weapon } stack)
            return true;

        if (HandsFull(player))
        {
            __result = false;
            return false;
        }

        bool opposite = stack.Attributes.GetString(HephTechMod.Pommel) switch
        {
            "stablebeacon" => __instance.Properties.Tags.Overlaps(rust) || __instance.Code is { Domain: "retrotale", Path: "bulk" },
            "unstablebeacon" => isResolute?.Invoke(__instance.Code) == true,
            _ => false
        };
        if (opposite) __1 *= weapon.OppositeBonus;
        return true;
    }
}
