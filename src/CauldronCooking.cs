using System;
using System.Linq;
using HarmonyLib;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

// Vanilla stack limits still apply everywhere except ingredient slots of a loaded cauldron.
internal static class CauldronCooking
{
    [ThreadStatic] private static ItemSlot? destination;

    internal static void Patch(Harmony harmony)
    {
        HarmonyMethod Method(string name) => new(typeof(CauldronCooking), name);
        foreach (var method in AccessTools.GetDeclaredMethods(typeof(ItemSlot)).Where(m => m.Name == nameof(ItemSlot.TryPutInto)))
        {
            int index = Array.FindIndex(method.GetParameters(), p => p.ParameterType == typeof(ItemSlot));
            if (index >= 0) harmony.Patch(method, prefix: Method(index == 0 ? nameof(FirstSink) : nameof(SecondSink)),
                finalizer: Method(nameof(Restore)));
        }
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ItemSlot), nameof(ItemSlot.CanTakeFrom)),
            prefix: Method(nameof(SlotSink)), finalizer: Method(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.TryMergeStacks)),
            prefix: Method(nameof(MergeSink)), finalizer: Method(nameof(Restore)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.GetMergableQuantity)),
            postfix: Method(nameof(Extend)));
    }

    private static void FirstSink(ItemSlot __0, out ItemSlot? __state) => Set(__0, out __state);
    private static void SecondSink(ItemSlot __1, out ItemSlot? __state) => Set(__1, out __state);
    private static void SlotSink(ItemSlot __instance, out ItemSlot? __state) => Set(__instance, out __state);
    private static void MergeSink(ItemStackMergeOperation __0, out ItemSlot? __state) => Set(__0.SinkSlot, out __state);
    private static void Set(ItemSlot slot, out ItemSlot? prior) { prior = destination; destination = slot; }
    private static void Restore(ItemSlot? __state) => destination = __state;

    private static void Extend(CollectibleObject __instance, ItemStack __0, ItemStack __1, ref int __result)
    {
        if (destination is not { Inventory: InventorySmelting inventory } slot ||
            inventory[1]?.Itemstack?.Collectible.Code is not { Domain: "hephtech" } code ||
            !code.Path.StartsWith("cauldron-", StringComparison.Ordinal) || !code.Path.EndsWith("-fired", StringComparison.Ordinal) ||
            !inventory.CookingSlots.Contains(slot) || !ReferenceEquals(slot.Itemstack, __0) ||
            !__instance.Equals(__0, __1, GlobalConstants.IgnoredStackAttributes) ||
            __result != Math.Min(Math.Max(0, __instance.MaxStackSize - __0.StackSize), __1.StackSize)) return;
        __result = Math.Min(144 - Math.Min(144, __0.StackSize), __1.StackSize);
    }
}
