using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

public sealed class MetallurgyMixing : ModSystem
{
    public sealed class Recipe
    {
        public string Metal = "";
        public string Additive = "";
        public string Output = "";
        public int MetalUnits;
        public int AdditiveQuantity;
        public int OutputUnits;
        public float MinimumTemperature;
        internal Item MetalItem = null!;
        internal Item AdditiveItem = null!;
        internal Item OutputItem = null!;
    }

    private Recipe[] recipes = [];
    public override void AssetsFinalize(ICoreAPI api)
    {
        if (api.Side != EnumAppSide.Server) return;
        var resource = api.Assets.Get(new AssetLocation("hephtech", "config/metallurgymixes.json"));
        var configured = resource.ToObject<Recipe[]>();
        var valid = new List<Recipe>();
        var pairs = new HashSet<(AssetLocation, AssetLocation)>();
        foreach (var recipe in configured)
        {
            if (string.IsNullOrWhiteSpace(recipe.Metal) || string.IsNullOrWhiteSpace(recipe.Additive) ||
                string.IsNullOrWhiteSpace(recipe.Output) ||
                api.World.GetItem(new AssetLocation(recipe.Metal)) is not { } metal ||
                api.World.GetItem(new AssetLocation(recipe.Additive)) is not { } additive ||
                api.World.GetItem(new AssetLocation(recipe.Output)) is not { } output ||
                additive == metal || recipe.MetalUnits is <= 0 or > 1000 ||
                recipe.OutputUnits <= 0 || recipe.OutputUnits > recipe.MetalUnits ||
                recipe.AdditiveQuantity <= 0 || !float.IsFinite(recipe.MinimumTemperature) || recipe.MinimumTemperature <= 0 ||
                !pairs.Add((metal.Code, additive.Code)))
            {
                api.Logger.Warning("[hephtech] Ignoring invalid or duplicate metallurgy mix {0} + {1}.", recipe.Metal, recipe.Additive);
                continue;
            }
            recipe.MetalItem = metal;
            recipe.AdditiveItem = additive;
            recipe.OutputItem = output;
            valid.Add(recipe);
        }
        recipes = valid.ToArray();
    }

    internal bool AcceptsAdditive(ItemStack stack) => recipes.Any(r => r.AdditiveItem == stack.Collectible);

    internal bool TryMix(IWorldAccessor world, MetallurgyFurnaceEntity.Bay source, MetallurgyFurnaceEntity.Bay destination,
        float furnaceTemperature, out int outputUnits)
    {
        outputUnits = 0;
        if (ReferenceEquals(source, destination) ||
            source.Crucible.Itemstack is not { Collectible: BlockSmeltedContainer filled } from ||
            destination.Crucible.Itemstack is not { Collectible: BlockSmeltingContainer empty } to ||
            source.Slots.Any(slot => !slot.Empty)) return false;

        var (metal, available) = filled.GetContents(world, from);
        if (metal == null || available <= 0 || filled.HasSolidifed(from, metal, world)) return false;
        var charge = destination.Slots.Where(slot => !slot.Empty).ToArray();
        if (charge.Length == 0) return false;
        float metalTemperature = from.Collectible.GetTemperature(world, from);
        var recipe = recipes.FirstOrDefault(r => r.MetalItem == metal.Collectible &&
            charge.All(slot => slot.Itemstack?.Collectible == r.AdditiveItem) &&
            charge.Sum(slot => slot.StackSize) == r.AdditiveQuantity &&
            available >= r.MetalUnits && metalTemperature >= r.MinimumTemperature &&
            furnaceTemperature >= r.MinimumTemperature);
        if (recipe == null ||
            world.GetBlock(empty.CodeWithVariant("type", "smelted")) is not BlockSmeltedContainer productCrucible)
            return false;

        int remainder = available - recipe.MetalUnits;
        var sourceReplacement = world.GetBlock(filled.CodeWithVariant("type", "fired"));
        if (remainder == 0 && sourceReplacement is not BlockSmeltingContainer) return false;
        var productMetal = new ItemStack(recipe.OutputItem);
        if (metalTemperature < productMetal.Collectible.GetMeltingPoint(world, null, new DummySlot(productMetal))) return false;
        var prepared = new ItemStack(productCrucible);
        productCrucible.SetContents(prepared, productMetal, recipe.OutputUnits);
        productCrucible.SetTemperature(world, prepared, metalTemperature, false);

        if (remainder == 0)
        {
            var fired = new ItemStack(sourceReplacement);
            fired.Collectible.SetTemperature(world, fired, metalTemperature, false);
            source.Crucible.Itemstack = fired;
        }
        else from.Attributes.SetInt("units", remainder);
        destination.Crucible.Itemstack = prepared;
        foreach (var slot in charge) slot.Itemstack = null;
        destination.Progress = 0;
        outputUnits = recipe.OutputUnits;
        return true;
    }
}
