using HarmonyLib;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace HephaestusTechnique;

internal sealed class FittingRenderer(ICoreClientAPI api) : IDisposable
{
    private static readonly AssetLocation ShapeCode = new("hephtech:shapes/item/fittings.json");
    private static readonly AssetLocation TextureCode = new("hephtech:textures/item/fitting-white.png");
    private readonly Dictionary<string, MultiTextureMeshRef> models = new(StringComparer.Ordinal);
    private Shape? shape;
    private bool disabled;
    private static FittingRenderer? active;

    internal void Start(Harmony harmony)
    {
        active = this;
        api.Event.LeaveWorld += Dispose;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CollectibleObject), nameof(CollectibleObject.OnBeforeRender)),
            postfix: new HarmonyMethod(typeof(FittingRenderer), nameof(AfterRender)));
    }

    private static void AfterRender(ItemStack __1, ref ItemRenderInfo __3) =>
        active?.Render(__1, __3);

    private void Render(ItemStack stack, ItemRenderInfo info)
    {
        if (disabled || stack.Item is not { Code: { Domain: "hephtech" } itemCode } item ||
            !(itemCode.Path.StartsWith("blade-", StringComparison.Ordinal) || item is GreatAxe) || !stack.Attributes.HasAttribute(SwordFittings.Key))
            return;

        var parts = SwordFittings.Slots.Select(entry => (entry.Slot, Component: SwordFittings.Installed(stack, entry.Slot, api.World)))
            .Where(entry => entry.Component != null && (item is not GreatAxe || entry.Slot is "pommel" or "peen" or "end-cap")).ToArray();
        if (parts.Length == 0) return;
        string key = itemCode + "|" + string.Join("|", parts.Select(entry => $"{entry.Slot}:{entry.Component!.Collectible.Code}"));
        if (models.TryGetValue(key, out var model))
        {
            info.ModelRef = model;
            return;
        }

        try
        {
            api.ItemTextureAtlas.GetOrInsertTexture(TextureCode, out _, out var position);
            if (position == null) return;
            if (shape == null)
            {
                shape = api.Assets.Get(ShapeCode).ToObject<Shape>();
                shape.ResolveReferences(api.Logger, "HephTech fittings");
            }
            var atlas = new FittingTexture(api.ItemTextureAtlas.Size, position);
            api.Tesselator.TesselateItem(item, out MeshData mesh);
            foreach (var (part, component) in parts)
            {
                api.Tesselator.TesselateShape("hephtech fitting", shape, out MeshData overlay, atlas,
                    null, 0, 0, 0, null, [part]);
                if (overlay.VerticesCount == 0) continue;
                // The Great Sword has a grip for two hands, so its pommel sits four units further back.
                if (item is GreatSword && part is ("pommel" or "peen" or "end-cap")) overlay.Translate(-.25f, 0, 0);
                // The Great Axe only shows what sits at the end of its haft. Its other parts are not where a sword has them.
                if (item is GreatAxe) overlay.Translate(-.5f, 0, 0);
                var (r, g, b) = Colour(part, component!.Collectible.Code);
                for (int i = 0; i < overlay.VerticesCount * 4; i += 4)
                {
                    overlay.Rgba[i] = (byte)(overlay.Rgba[i] * r / 255);
                    overlay.Rgba[i + 1] = (byte)(overlay.Rgba[i + 1] * g / 255);
                    overlay.Rgba[i + 2] = (byte)(overlay.Rgba[i + 2] * b / 255);
                }
                mesh.AddMeshData(overlay);
            }
            if (models.Count == 128)
            {
                var victim = models.First();
                models.Remove(victim.Key);
                victim.Value.Dispose();
            }
            model = api.Render.UploadMultiTextureMesh(mesh);
            models.Add(key, model);
            info.ModelRef = model;
        }
        catch (Exception error)
        {
            disabled = true;
            api.Logger.Warning("HephTech could not render weapon fittings: {0}", error.Message);
        }
    }

    private static (int R, int G, int B) Colour(string part, AssetLocation code)
    {
        if (part == "factor") return code.Path switch
        {
            "factor-rungin" => (215, 171, 72),
            "factor-darkness" => (72, 55, 89),
            "factor-machine" => (116, 149, 172),
            "factor-fungus" => (124, 171, 108),
            "factor-heatsink" => (221, 113, 60),
            _ => (225, 223, 201)
        };
        if (part == "wrap")
        {
            return code switch
            {
                { Domain: "hephtech" } => (169, 91, 53),
                { Path: "flaxtwine" or "rope" } => (188, 161, 119),
                { Path: "leather-normal-red" } => (130, 48, 43),
                { Path: "leather-normal-black" } => (47, 43, 38),
                _ => (117, 74, 48)
            };
        }

        if (part == "coat") return code.Path switch
        {
            "charcoal" => (56, 61, 67),
            "resin" => (192, 129, 71),
            _ => (230, 219, 181)
        };
        if (part.EndsWith("encrusting", StringComparison.Ordinal))
        {
            if (code.Path.Contains("amethyst", StringComparison.Ordinal)) return (149, 95, 198);
            if (code.Path.Contains("olivine", StringComparison.Ordinal)) return (112, 176, 81);
            if (code.Path.Contains("diamond", StringComparison.Ordinal)) return (185, 222, 237);
            return (221, 222, 202);
        }

        if (code.Domain == "stabilityspikes") return code.Path == "stablebeacon" ? (82, 188, 151) : (166, 62, 47);
        return part switch
        {
            "guard-adornment" or "hilt-adornment" or "emblem" => (201, 157, 71),
            "grip-piece" => (83, 58, 39),
            _ => (151, 159, 166)
        };
    }

    public void Dispose()
    {
        if (active == this) active = null;
        api.Event.LeaveWorld -= Dispose;
        foreach (var model in models.Values) model.Dispose();
        models.Clear();
    }

    private sealed class FittingTexture(Size2i size, TextureAtlasPosition position) : ITexPositionSource
    {
        public Size2i AtlasSize => size;
        public TextureAtlasPosition this[string textureCode] => position;
    }
}
