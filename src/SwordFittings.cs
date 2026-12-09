using System.Text;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Datastructures;

namespace HephaestusTechnique;

internal enum Tray { Pommel, Grip, Guard, Blade, Coats, Factor }

internal static class SwordFittings
{
    internal static TagSet WeaponTag;
    internal static TagSet RangedWeaponTag;
    internal const string Key = "hephtech-fittings";
    internal static readonly (string Slot, Tray Tray)[] Slots =
    [
        ("blade", Tray.Blade),
        ("quillon-block", Tray.Guard), ("quillon", Tray.Guard), ("rings-loops", Tray.Guard),
        ("connector", Tray.Grip), ("end-cap", Tray.Grip), ("grip-piece", Tray.Grip),
        ("wrap", Tray.Grip), ("riser", Tray.Grip), ("ferrule", Tray.Grip),
        ("pommel", Tray.Pommel), ("peen", Tray.Pommel), ("emblem", Tray.Guard),
        ("guard-adornment", Tray.Guard), ("guard-encrusting", Tray.Guard),
        ("hilt-adornment", Tray.Grip), ("hilt-encrusting", Tray.Grip),
        ("coat", Tray.Coats), ("factor", Tray.Factor)
    ];

    internal static string? PartFor(Tray tray, ItemStack stack)
    {
        if (tray == Tray.Blade)
            return stack.Collectible.Tool is EnumTool.Sword or EnumTool.Spear ||
                stack.Collectible.GetTags(stack).Overlaps(WeaponTag) ? "blade" : null;
        if (tray == Tray.Pommel && HephTechMod.BeaconPommel(stack) != null) return "pommel";

        if (tray == Tray.Factor) return WeaponFactors.Kind(stack) != null ? "factor" : null;

        var code = stack.Collectible.Code;
        if (code is { Domain: "hephtech" } && code.Path.StartsWith("swordpart-", StringComparison.Ordinal))
        {
            var part = stack.Collectible.Variant["part"];
            return Slots.Any(entry => entry.Tray == tray && entry.Slot == part) ? part : null;
        }

        if (code.Domain != "game") return null;
        if (tray == Tray.Grip && (code.Path is "rope" or "flaxtwine" ||
            code.Path.StartsWith("leather-normal-", StringComparison.Ordinal))) return "wrap";
        if (tray == Tray.Coats && code.Path is "beeswax" or "resin" or "charcoal") return "coat";
        if (tray is Tray.Grip or Tray.Guard && (code.Path is "clearquartz" or "amethyst" ||
            code.Path.StartsWith("gem-", StringComparison.Ordinal)))
            return tray == Tray.Guard ? "guard-encrusting" : "hilt-encrusting";
        return null;
    }

    internal static ItemStack? Installed(ItemStack sword, string part, IWorldAccessor world)
    {
        var component = sword.Attributes.GetTreeAttribute(Key)?.GetItemstack(part);
        return component != null && component.ResolveBlockOrItem(world) ? component : null;
    }

    internal static ItemStack? Install(ItemStack sword, string part, ItemStack component, IWorldAccessor world)
    {
        var previous = Installed(sword, part, world);
        var fittings = sword.Attributes.GetOrAddTreeAttribute(Key);
        fittings.SetItemstack(part, component);
        if (part == "pommel")
        {
            string? original = sword.Attributes.GetString(HephTechMod.Pommel);
            if (previous == null && original is "stablebeacon" or "unstablebeacon" &&
                world.GetBlock(new AssetLocation("stabilityspikes", original)) is { } block)
                previous = new ItemStack(block);
            if (HephTechMod.BeaconPommel(component) is { } beacon)
                sword.Attributes.SetString(HephTechMod.Pommel, beacon);
            else sword.Attributes.RemoveAttribute(HephTechMod.Pommel);
        }
        return part == "coat" ? null : previous;
    }

    internal static void AppendTooltip(ItemStack sword, StringBuilder info, IWorldAccessor world)
    {
        if (!sword.Attributes.HasAttribute(Key)) return;
        foreach (var (part, _) in Slots)
            if (Installed(sword, part, world) is { } item)
                info.AppendLine(Lang.Get("hephtech:table-slot", Name(part), item.GetName()));
        if (Installed(sword, "factor", world) is { } factor)
            info.AppendLine(WeaponFactors.Tooltip(sword, factor));
    }

    internal static string Name(string part) => Lang.Get($"hephtech:part-{part}");
}
