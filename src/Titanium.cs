using System.Text;
using System.Text.RegularExpressions;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.API.Util;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

/// <summary>
/// Titan Smithing. The game has titanium ingots but nothing to forge from them, so this gives every steel tool, weapon, shield part and
/// armor piece a titanium twin before the game reads its item files, and adds titanium to the recipes that make them.
/// It works on the loaded files, so changes other mods patched into them are kept.
/// </summary>
public sealed class TitaniumMetal : ModSystem
{
    private const string Steel = "steel", Titanium = "titanium";
    private static readonly string[] Own = ["blade-falx-steel"]; // This mod has its own titanium falx.
    private static readonly string[] Extra = ["itemtypes/part/boss.json", "itemtypes/part/hoop.json", "itemtypes/part/metalchain.json", "itemtypes/part/metalscale.json", "itemtypes/part/metallamellae.json",
        "itemtypes/part/metalnailsandstrips.json", "itemtypes/part/armorparts-plate.json", "itemtypes/part/armorparts-plate-visor.json", "itemtypes/wearable/seraph/armor.json",
        "entities/nonliving/projectile/spear.json", "entities/nonliving/projectile/arrow.json"];
    private static readonly Regex SteelWord = new(@"\bsteel\b");
    // How titanium compares with steel. Armor slows its wearer half as much.
    private static readonly Dictionary<string, double> Scale = new(StringComparer.OrdinalIgnoreCase)
    { ["durability"] = 1.25, ["miningspeed"] = 1.1, ["attackpower"] = 1.1, ["damage"] = 1.1, ["statModifiers"] = .5 };

    private readonly HashSet<string> made = [];

    public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Server;

    // After JSON patches (0.05), before items are read (0.2).
    public override double ExecuteOrder() => .1;

    public override void AssetsLoaded(ICoreAPI api)
    {
        foreach (string metal in (string[])["ingot", "metalbit", "metalplate"]) made.Add($"{metal}-{Titanium}");
        var types = api.Assets.GetMany("itemtypes/tool", "game").Concat(Extra.Select(path => api.Assets.TryGet(new AssetLocation("game", path))));
        foreach (var asset in types)
            if (asset != null) Rewrite(api, asset, AddType);
        foreach (string resource in (string[])["resource/ingot", "part/metalplate", "resource/workitem"])
            if (api.Assets.TryGet(new AssetLocation("game", $"itemtypes/{resource}.json")) is { } asset) Rewrite(api, asset, AllowSteelAnvil);
        foreach (string folder in (string[])["recipes/smithing", "recipes/grid"])
            foreach (var asset in api.Assets.GetMany(folder, "game")) Rewrite(api, asset, AddToRecipes);
    }

    private static void Rewrite(ICoreAPI api, IAsset asset, System.Func<JToken, bool> change)
    {
        try
        {
            string text = asset.ToText();
            if (!text.Contains(Steel)) return;
            var json = JToken.Parse(text);
            if (!change(json)) return;
            asset.Data = Encoding.UTF8.GetBytes(json.ToString());
            asset.IsPatched = true;
        }
        catch (Exception e)
        {
            api.Logger.Error("[hephtech] Could not add titanium to {0}, it stays as it was.", asset.Location);
            api.Logger.Error(e);
        }
    }

    // ---- Items ----

    private bool AddType(JToken file)
    {
        if (file is not JObject type || type["code"]?.ToString() is not { } code) return false;
        List<string> codes = [code];
        bool found = false;
        foreach (var group in type["variantgroups"]?.OfType<JObject>() ?? [])
        {
            if (group["states"] is not JArray states)
            {
                // All metals of the game, titanium among them. "allowedVariants" then says which of them are used.
                if (group["loadFromProperties"]?.ToString() != "block/metal") return false;
                found = true;
                codes = codes.Select(start => $"{start}-{Steel}").ToList();
                continue;
            }
            var names = states.Select(state => state.ToString()).ToList();
            if (names.Contains(Titanium)) return false; // Another mod was here first.
            if (names.Contains(Steel))
            {
                found = true;
                states.Add(Titanium);
                names = [Steel];
            }
            codes = codes.SelectMany(start => names.Select(name => $"{start}-{name}")).ToList();
        }
        if (!found)
        {
            // The round shield keeps its metals in its attributes instead of in item variants.
            AddToLists(type);
            return code == "shield";
        }
        var allowed = Codes(type, "allowedVariants");
        var skipped = Codes(type, "skipVariants");
        codes = codes.Where(steel => (allowed.Count == 0 || allowed.Any(entry => WildcardUtil.Match(entry, steel))) &&
            !skipped.Any(entry => WildcardUtil.Match(entry, steel)) && !Own.Contains(steel)).ToList();
        foreach (string own in Own.Where(own => own.StartsWith(code + "-", StringComparison.Ordinal)))
        {
            if (type["skipVariants"] is not JArray list) type["skipVariants"] = list = [];
            list.Add(Twin(own));
        }
        AddByType(type, codes, "");
        UsePlateTexture(type);
        ShowInHandbook(type);
        foreach (string steel in codes) made.Add(Twin(steel));
        return true;

        static List<string> Codes(JObject type, string key)
        {
            if (type[key] is not JArray list) return [];
            foreach (string entry in list.Select(entry => entry.ToString()).Where(entry => SteelWord.IsMatch(entry)).ToArray())
                if (!entry.StartsWith('@')) list.Add(Twin(entry));
            return list.Select(entry => entry.ToString()).ToList();
        }
    }

    /// <summary>The game has no plain titanium sheet texture, so titanium takes its plate texture there.</summary>
    private static void UsePlateTexture(JObject type)
    {
        const string sheet = "block/metal/sheet-plain/{metal}1";
        if (type["textures"] is not JObject textures || type["texturesByType"] != null) return;
        var plate = (JObject)textures.DeepClone();
        var paths = Leaves(plate).Where(leaf => leaf.Type == JTokenType.String && (string)leaf! == sheet).ToArray();
        if (paths.Length == 0) return;
        foreach (var path in paths) path.Value = $"block/metal/plate/{Titanium}";
        type.Remove("textures");
        type["texturesByType"] = new JObject { [$"*-{Titanium}"] = plate, ["*"] = textures };
    }

    /// <summary>The game hides titanium in its handbook because nothing could be done with it.</summary>
    private static bool ShowInHandbook(JToken type) =>
        (type["attributes"]?["handbook"]?["excludeByType"] as JObject)?.Remove($"*-{Titanium}") == true;

    /// <summary>Titanium asks for an anvil one tier above steel, which the game does not have. Steel has to do.</summary>
    private static bool AllowSteelAnvil(JToken type)
    {
        ShowInHandbook(type);
        if (type["attributes"] is not JObject attributes) type["attributes"] = attributes = [];
        if (attributes["requiresAnvilTierByType"] is not JObject tiers) attributes["requiresAnvilTierByType"] = tiers = [];
        tiers.Remove($"*-{Titanium}");
        tiers.AddFirst(new JProperty($"*-{Titanium}", TitanSmithing.SteelTier));
        return true;
    }

    private static string Twin(string text) => SteelWord.Replace(text, Titanium);

    /// <summary>Every "...ByType" table picks its first match, so titanium goes to the front wherever it would get something else than steel does.</summary>
    private static void AddByType(JToken json, List<string> codes, string name)
    {
        foreach (var property in (json as JObject)?.Properties().ToArray() ?? [])
        {
            if (!property.Name.EndsWith("ByType", StringComparison.OrdinalIgnoreCase) || property.Value is not JObject table)
            {
                AddByType(property.Value, codes, property.Name);
                continue;
            }
            string key = property.Name[..^"ByType".Length];
            foreach (var entry in table.Properties()) AddByType(entry.Value, codes, key);
            // Only iron and its kin can be quenched.
            if (key.Equals("behaviors", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (string steel in codes)
            {
                var from = First(steel);
                var now = First(Twin(steel));
                if (from == null || !Scale.ContainsKey(key) && now == from || now?.Name.Contains(Titanium) == true) continue;
                var value = from.Value.DeepClone();
                foreach (var text in Leaves(value).Where(leaf => leaf.Type == JTokenType.String).ToArray())
                    text.Value = Twin((string)text.Value!);
                if (Scale.TryGetValue(key, out double scale))
                    foreach (var number in Leaves(value).Where(leaf => leaf.Type is JTokenType.Integer or JTokenType.Float).ToArray())
                    {
                        double scaled = (double)number * scale;
                        number.Value = key.Equals("durability", StringComparison.OrdinalIgnoreCase) ? (long)Math.Round(scaled) : Math.Round(scaled, 3);
                    }
                table.AddFirst(new JProperty(Twin(steel), value));
            }

            JProperty? First(string code) => table.Properties().FirstOrDefault(entry => WildcardUtil.Match(entry.Name, code));
        }
        foreach (var item in json as JArray ?? []) AddByType(item, codes, name);
    }

    private static IEnumerable<JValue> Leaves(JToken value) =>
        value is JValue single ? [single] : ((JContainer)value).DescendantsAndSelf().OfType<JValue>();

    private static void AddToLists(JObject type)
    {
        foreach (var list in type.Descendants().OfType<JArray>().ToArray())
            if (list.Any(entry => entry.Type == JTokenType.String && (string)entry! == Steel)) list.Add(Titanium);
        foreach (var gain in type.Descendants().OfType<JProperty>().Where(entry => entry.Name == Steel).ToArray())
            gain.AddAfterSelf(new JProperty(Titanium, gain.Value.DeepClone()));
    }

    // ---- Recipes ----

    private bool AddToRecipes(JToken file)
    {
        bool changed = false;
        var recipes = file as JArray;
        foreach (var recipe in recipes?.OfType<JObject>().ToArray() ?? [(JObject)file])
        {
            changed |= AddToSharedMetals(recipe, recipes);
            var metals = recipe.Descendants().OfType<JObject>()
                .Where(part => part["allowedVariants"] is JArray names && names.Any(name => name.ToString() == Steel) && names.All(name => name.ToString() != Titanium)).ToArray();
            if (metals.Length == 0 || metals.Any(part => part["code"]?.ToString() is not { } code || !Exists(code.Replace("*", Titanium)))) continue;
            // A named metal decides what comes out, and that has to exist too.
            string output = recipe["output"]?["code"]?.ToString() ?? "";
            foreach (var part in metals)
                if (part["name"]?.ToString() is { } name) output = output.Replace($"{{{name}}}", Titanium);
            if (output.Contains(Titanium) && !Exists(output)) continue;
            foreach (var part in metals) ((JArray)part["allowedVariants"]!).Add(Titanium);
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// Recipes can also list their metals once for all ingredients, next to lists of other things such as the kind of weapon. Titanium
    /// joins such a list when everything in the recipe exists in titanium, and gets a recipe of its own when only some kinds do.
    /// </summary>
    private bool AddToSharedMetals(JObject recipe, JArray? recipes)
    {
        if (recipe["allowedVariants"] is not JObject lists || recipe["output"] is not JObject output) return false;
        var metals = lists.Properties().FirstOrDefault(list => list.Value is JArray names && names.Any(name => name.ToString() == Steel));
        if (metals == null || metals.Value.Any(name => name.ToString() == Titanium)) return false;
        string metal = $"{{{metals.Name}}}";
        // Blocks and items that keep their metal in their attributes only know the metals the game gives them.
        if (output["attributes"]?.ToString().Contains(metal) == true) return false;
        string[] codes = recipe.Descendants().OfType<JProperty>().Where(part => part.Name == "code").Select(part => part.Value.ToString())
            .Where(code => code.Contains(metal)).Select(code => code.Replace(metal, Titanium)).Distinct().ToArray();
        if (codes.Length == 0) return false;

        var kinds = lists.Properties().FirstOrDefault(list => list != metals && list.Value is JArray && codes.Any(code => code.Contains($"{{{list.Name}}}")));
        if (kinds == null)
        {
            if (!codes.All(Exists)) return false;
            ((JArray)metals.Value).Add(Titanium);
            return true;
        }
        var known = kinds.Value.Where(kind => codes.All(code => Exists(code.Replace($"{{{kinds.Name}}}", kind.ToString())))).ToArray();
        if (known.Length == 0) return false;
        if (known.Length == kinds.Value.Count())
        {
            ((JArray)metals.Value).Add(Titanium);
            return true;
        }
        if (recipes == null) return false;
        var twin = (JObject)recipe.DeepClone();
        twin["allowedVariants"]![metals.Name] = new JArray(Titanium);
        twin["allowedVariants"]![kinds.Name] = new JArray(known.Select(kind => kind.DeepClone()));
        recipes.Add(twin);
        return true;
    }

    private bool Exists(string code)
    {
        if (code.StartsWith("game:", StringComparison.Ordinal)) code = code[5..];
        return made.Contains(code) || made.Any(known => WildcardUtil.Match(Regex.Replace(code, @"\{\w+\}", "*"), known));
    }
}

/// <summary>Titanium only goes onto an anvil for a smith who has read Titan Smithing and filed it nearby, and only into the molds for springs and trap jaws.</summary>
internal static class TitanSmithing
{
    internal const string Technique = "titansmithing";
    internal const int SteelTier = 4;

    internal static void Patch(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityAnvil), "TryPut"), prefix: new HarmonyMethod(typeof(TitanSmithing), nameof(BeforePut)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityToolMold), nameof(BlockEntityToolMold.GetMoldedStacks)),
            postfix: new HarmonyMethod(typeof(TitanSmithing), nameof(AfterMold)));
    }

    private static bool IsTitanium(ItemStack? stack) => stack?.Collectible is { Code.Domain: "game" } metal &&
        (metal.Variant["metal"] ?? metal.Variant["material"]) == "titanium";

    private static bool IsSpringOrJaw(Block mold) => mold is { Code.Domain: "hephtech" } && mold.Variant["tooltype"] is "spring" or "beartrapjaw";

    private static bool BeforePut(BlockEntityAnvil __instance, IPlayer __1, ref bool __result)
    {
        var held = __1?.InventoryManager.ActiveHotbarSlot?.Itemstack;
        if (!IsTitanium(held) || held!.Collectible.GetCollectibleInterface<IAnvilWorkable>() == null) return true;
        if (Problem(__instance, __1!) is not { } problem) return true;
        if (__1 is IServerPlayer player) player.SendIngameError("hephtech-technique", Lang.Get("hephtech:" + problem));
        __result = true;
        return false;
    }

    internal static string? Problem(BlockEntityAnvil anvil, IPlayer player) =>
        !SmithManual.HasLearned(player.Entity, Technique) ? $"learn-{Technique}"
        : !ReferenceEntity.HasManualNear(anvil.Api.World, player, anvil.Pos, Technique) ? $"missing-reference-{Technique}"
        : anvil.OwnMetalTier < SteelTier ? "titan-anvil" : null;

    private static void AfterMold(BlockEntityToolMold __instance, ItemStack? __0, ref ItemStack[]? __result)
    {
        if (IsTitanium(__0) && !IsSpringOrJaw(__instance.Block) && __result?.Length > 0) __result = [];
    }
}

/// <summary>The Book of Spears: a hot spearhead welded to a spear makes a Biprong, one more makes a Trident.</summary>
internal static class ProngedSpears
{
    internal const string Technique = "spears";

    /// <summary>What the held spear turns into with one more head, and the spearhead it takes.</summary>
    internal static (string Product, AssetLocation Head)? Next(ItemStack held)
    {
        var (product, metal) = held.Collectible.Code switch
        {
            { Domain: "game" } code when code.Path.StartsWith("spear-generic-", StringComparison.Ordinal) => ("biprong", held.Collectible.Variant["material"]),
            { Domain: "hephtech" } code when code.Path.StartsWith("biprong-", StringComparison.Ordinal) => ("trident", held.Collectible.Variant["metal"]),
            _ => ("", null)
        };
        return metal == null ? null : ($"{product}-{metal}", new AssetLocation("game", $"spearhead-{metal}"));
    }

    private static string MetalOf(ItemStack head) => head.Collectible.Variant["material"] ?? head.Collectible.Variant["metal"];

    internal static bool IsHot(IWorldAccessor world, ItemStack head)
    {
        var metal = world.GetItem(new AssetLocation("game", $"ingot-{MetalOf(head)}"));
        float melting = metal?.GetMeltingPoint(world, null, new DummySlot(new ItemStack(metal))) ?? 0;
        return head.Collectible.GetTemperature(world, head) >= melting / 2;
    }

    internal static string? Problem(IWorldAccessor world, BlockEntityAnvil anvil, IPlayer player, ItemStack head)
    {
        string metal = MetalOf(head);
        if (metal == "titanium" && TitanSmithing.Problem(anvil, player) is { } titan) return titan;
        if (world.GetItem(new AssetLocation("game", $"ingot-{metal}")) is ItemIngot ingot && ingot.GetRequiredAnvilTier(new ItemStack(ingot)) > anvil.OwnMetalTier) return "weak-anvil";
        return IsHot(world, head) ? null : head.Collectible.Variant["material"] == null ? "cold-plate" : "cold-spearhead";
    }
}
