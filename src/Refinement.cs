using System.Text;
using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

/// <summary>
/// The Minerologist Refinement Book. Dirty Slime from RetroTale is worked into glowing iron or steel. The metal remembers it on the way
/// from the mold over the anvil to the finished pickaxe, and that pickaxe shows ore through the rock whenever it breaks some.
/// </summary>
internal static class Refinement
{
    internal const string Technique = "minerologist", Infused = "hephtech-slime", SightKey = "hephtech-oresight";
    private const float Heat = 900;
    internal static readonly AssetLocation Slime = new("retrotale", "dirty-slime");

    internal static void Patch(Harmony harmony)
    {
        HarmonyMethod Own(string name) => new(typeof(Refinement), name);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockAnvil), nameof(BlockAnvil.OnBlockInteractStart)), prefix: Own(nameof(BeforeStation)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockIngotMold), nameof(BlockIngotMold.OnBlockInteractStart)), prefix: Own(nameof(BeforeStation)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityAnvil), "TryPut"), prefix: Own(nameof(BeforePut)), postfix: Own(nameof(AfterPut)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(BlockEntityAnvil), nameof(BlockEntityAnvil.CheckIfFinished)),
            prefix: Own(nameof(BeforeFinish)), finalizer: Own(nameof(AfterFinish)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.OnCreatedByCrafting)), postfix: Own(nameof(AfterCrafting)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.GetHeldItemInfo)), postfix: Own(nameof(AddInfo)));
    }

    private static bool Has(ItemStack? stack) => stack?.Attributes.GetBool(Infused) == true;
    private static bool Refinable(ItemStack? stack) => stack?.Collectible is { } metal &&
        metal.FirstCodePart() is "ingot" or "workitem" && metal.Variant["metal"] is "iron" or "steel";

    // ---- Slime into metal ----

    private static bool BeforeStation(IWorldAccessor __0, IPlayer __1, BlockSelection __2, ref bool __result)
    {
        if (__2?.Position is not { } pos || __1.InventoryManager.ActiveHotbarSlot is not { } slot || slot.Itemstack?.Collectible.Code != Slime) return true;
        __result = true;
        if (__0.Side == EnumAppSide.Server && __1 is IServerPlayer player && __0.Claims.TryAccess(player, pos, EnumBlockAccessFlags.Use)) Infuse(__0, player, pos, slot);
        return false;
    }

    private static void Infuse(IWorldAccessor world, IServerPlayer player, BlockPos pos, ItemSlot slot)
    {
        var station = world.BlockAccessor.GetBlockEntity(pos);
        ItemStack?[] pieces = station switch
        {
            BlockEntityAnvil anvil => [anvil.WorkItemStack],
            BlockEntityIngotMold mold => [mold.ContentsLeft, mold.ContentsRight],
            _ => []
        };
        var metal = pieces.Where(Refinable).ToArray();
        var fresh = metal.FirstOrDefault(stack => !Has(stack));
        string? problem = !SmithManual.HasLearned(player.Entity, Technique) ? $"learn-{Technique}"
            : !ReferenceEntity.HasManualNear(world, player, pos, Technique) ? $"missing-reference-{Technique}"
            : metal.Length == 0 ? "refine-metal"
            : fresh == null ? "refine-done"
            : fresh.Collectible.GetTemperature(world, fresh) < Heat ? "refine-cold" : null;
        if (problem != null)
        {
            player.SendIngameError("hephtech-technique", Lang.Get("hephtech:" + problem));
            return;
        }
        fresh!.Attributes.SetBool(Infused, true);
        slot.TakeOut(1);
        slot.MarkDirty();
        station!.MarkDirty(true);
        var at = new Vec3d(pos.X + .5, pos.InternalY + 1, pos.Z + .5);
        world.PlaySoundAt(new AssetLocation("game:sounds/sizzle"), at.X, at.Y, at.Z);
        world.SpawnParticles(new SimpleParticleProperties(12, 8, ColorUtil.ToRgba(160, 120, 104, 70), at.AddCopy(-.25, -.3, -.25), at.AddCopy(.25, 0, .25),
            new Vec3f(-.2f, .3f, -.2f), new Vec3f(.2f, .9f, .2f), 1.4f, -.04f, .25f, .6f, EnumParticleModel.Quad));
        player.SendMessage(GlobalConstants.GeneralChatGroup, Lang.Get("hephtech:refine-infused"), EnumChatType.Notification);
    }

    // ---- Metal into pickaxe ----

    private static void BeforePut(IPlayer __1, out bool __state) => __state = Has(__1?.InventoryManager.ActiveHotbarSlot?.Itemstack);

    private static void AfterPut(BlockEntityAnvil __instance, bool __result, bool __state)
    {
        // An ingot turns into a new work item on the anvil and would forget the slime.
        if (__result && __state) __instance.WorkItemStack?.Attributes.SetBool(Infused, true);
    }

    /// <summary>The anvil hands out a copy of the recipe's product, so the product carries the mark for just that moment.</summary>
    private static void BeforeFinish(BlockEntityAnvil __instance, out ItemStack? __state)
    {
        __state = null;
        if (!Has(__instance.WorkItemStack) || __instance.SelectedRecipe?.Output?.ResolvedItemstack is not { } product ||
            product.Collectible.FirstCodePart() != "pickaxehead") return;
        (__state = product).Attributes.SetBool(Infused, true);
    }

    private static void AfterFinish(ItemStack? __state) => __state?.Attributes.RemoveAttribute(Infused);

    private static void AfterCrafting(ItemSlot[] __0, ItemSlot __1)
    {
        if (__1?.Itemstack is { } made && made.Collectible.Tool == EnumTool.Pickaxe && __0.Any(slot => Has(slot?.Itemstack)))
            made.Attributes.SetBool(Infused, true);
    }

    private static void AddInfo(ItemSlot __0, StringBuilder __1)
    {
        if (__0?.Itemstack is not { } stack || !Has(stack)) return;
        __1.AppendLine(Lang.Get(stack.Collectible.Tool == EnumTool.Pickaxe ? "hephtech:refine-pickaxe" : "hephtech:refine-piece"));
    }

    // ---- Sight ----

    internal static void AfterBreak(IServerPlayer player, Block broken)
    {
        if (broken.BlockMaterial is not (EnumBlockMaterial.Stone or EnumBlockMaterial.Ore) ||
            player.InventoryManager.ActiveHotbarSlot?.Itemstack is not { } tool || tool.Collectible.Tool != EnumTool.Pickaxe || !Has(tool)) return;
        player.Entity.WatchedAttributes.SetInt(SightKey, player.Entity.WatchedAttributes.GetInt(SightKey) + 1);
    }
}

/// <summary>Outlines every ore block within 12 blocks for two seconds, with nothing hiding it.</summary>
internal sealed class OreGlimpse : IRenderer
{
    private const int Radius = 12, Most = 400;
    private const float Seconds = 2;
    private static readonly Dictionary<string, Vec4f> Colors = new()
    {
        ["nativecopper"] = new(1, .5f, .25f, 1), ["malachite"] = new(.2f, .85f, .5f, 1), ["cassiterite"] = new(.75f, .7f, .6f, 1),
        ["nativegold"] = new(1, .84f, .2f, 1), ["nativesilver"] = new(.85f, .92f, 1, 1), ["galena"] = new(.55f, .6f, .75f, 1),
        ["hematite"] = new(.8f, .25f, .2f, 1), ["limonite"] = new(.85f, .6f, .2f, 1), ["magnetite"] = new(.45f, .45f, .55f, 1),
        ["bituminouscoal"] = new(.3f, .3f, .35f, 1), ["lignite"] = new(.4f, .3f, .22f, 1), ["anthracite"] = new(.2f, .2f, .28f, 1),
        ["cinnabar"] = new(1, .1f, .15f, 1), ["sulfur"] = new(1, 1, .3f, 1), ["lapislazuli"] = new(.2f, .35f, 1, 1), ["emerald"] = new(.1f, 1, .35f, 1),
        ["diamond"] = new(.6f, 1, 1, 1), ["uranium"] = new(.5f, 1, .2f, 1), ["bismuthinite"] = new(.8f, .55f, .9f, 1), ["sphalerite"] = new(.7f, .5f, .35f, 1)
    };
    private static readonly Vec4f Plain = new(.95f, .95f, .95f, 1);
    private readonly ICoreClientAPI api;
    private readonly Matrixf matrix = new();
    private List<(BlockPos Pos, Vec4f Color)> found = [];
    private WireframeCube? cube;
    private int seen = -1;
    private float left;

    public double RenderOrder => .95;
    public int RenderRange => 32;

    internal OreGlimpse(ICoreClientAPI api)
    {
        this.api = api;
        api.Event.RegisterRenderer(this, EnumRenderStage.AfterFinalComposition, "hephtech-oreglimpse");
        api.Event.LeaveWorld += () => cube?.Dispose();
    }

    public void OnRenderFrame(float dt, EnumRenderStage stage)
    {
        if (api.World.Player?.Entity is not { } me) return;
        int broken = me.WatchedAttributes.GetInt(Refinement.SightKey);
        if (seen < 0) seen = broken;
        if (broken != seen)
        {
            seen = broken;
            left = Seconds;
            Scan(me.Pos.AsBlockPos);
        }
        if (left <= 0) return;
        if (!api.IsGamePaused) left -= dt;
        if (found.Count == 0) return;
        cube ??= WireframeCube.CreateUnitCube(api, -1);
        var render = api.Render;
        var program = api.Shader.GetProgram((int)EnumShaderProgram.Wireframe);
        program.Use();
        render.LineWidth = 2;
        render.GLDisableDepthTest();
        render.GLDepthMask(false);
        render.GlToggleBlend(true);
        program.Uniform("origin", 0f, 0f, 0f);
        program.UniformMatrix("projectionMatrix", render.CurrentProjectionMatrix);
        float fade = Math.Clamp(left * 2, 0, 1);
        foreach (var (pos, color) in found)
        {
            matrix.Set(render.CameraMatrixOrigin).Translate(pos.X - me.CameraPos.X, pos.InternalY - me.CameraPos.Y, pos.Z - me.CameraPos.Z);
            program.UniformMatrix("modelViewMatrix", matrix.Values);
            program.Uniform("colorIn", new Vec4f(color.R, color.G, color.B, fade));
            render.RenderMesh(cube.modelRef);
        }
        program.Stop();
        render.LineWidth = 1.6f;
        render.GLEnableDepthTest();
        render.GLDepthMask(true);
    }

    private void Scan(BlockPos middle)
    {
        var next = new List<(BlockPos Pos, Vec4f Color)>();
        api.World.BlockAccessor.WalkBlocks(middle.AddCopy(-Radius, -Radius, -Radius), middle.AddCopy(Radius, Radius, Radius), (block, x, y, z) =>
        {
            if (block.Id == 0 || block.FirstCodePart() != "ore" || middle.DistanceTo(x, y, z) > Radius) return;
            string path = block.Code.Path;
            next.Add((new BlockPos(x, y, z, middle.dimension), Colors.FirstOrDefault(pair => path.Contains(pair.Key)).Value ?? Plain));
        });
        found = next.Count <= Most ? next : next.OrderBy(ore => ore.Pos.DistanceSqTo(middle.X, middle.Y, middle.Z)).Take(Most).ToList();
    }

    public void Dispose() { }
}
