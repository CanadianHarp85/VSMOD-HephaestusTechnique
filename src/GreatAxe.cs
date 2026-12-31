using System.Text;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Util;

namespace HephaestusTechnique;

/// <summary>A massive axe for both hands. It hits harder than the Great Sword but swings slower, and it only fights: it fells no trees.</summary>
public sealed class GreatAxe : TwoHandedWeapon
{
    internal const string Technique = "greataxe";
    internal const int Plates = 2;

    /// <summary>The Great Axe a held axe turns into, and the hot plates it takes.</summary>
    internal static (string Product, AssetLocation Plate)? Next(ItemStack held)
    {
        if (held.Collectible.Code is not { Domain: "game" } code || !code.Path.StartsWith("axe-", StringComparison.Ordinal) ||
            held.Collectible.Variant["type"] is not ("felling" or "bearded" or "battle") ||
            held.Collectible.Variant["material"] is not { } metal) return null;
        return ($"greataxe-{metal}", new AssetLocation("game", $"metalplate-{metal}"));
    }
}

/// <summary>
/// The Great Axe's own animations: a slow two-handed swing, and a rest with the axe over the shoulder. The game times a blow by its
/// animation, so the slow swing is what makes the axe slow. The swing is a copy of the game's axe swing, made when the files are
/// loaded so that it fits every player model that has one.
/// </summary>
public sealed class GreatAxeAnimations : ModSystem
{
    private const string Bodies = "shapes/entity/humanoid/", Swing = "hephtech-greataxehit", Rest = "hephtech-greataxeidle";
    private const float SwingSpeed = .945f; // 34 frames at 30 a second: 1.2 seconds, the Great Sword takes 0.77.
    private const float SoundFrame = 17, HitFrame = 21;

    // After JSON patches (0.05), before entities and shapes are read.
    public override double ExecuteOrder() => .1;

    public override void AssetsLoaded(ICoreAPI api)
    {
        // The game also keeps the player's animations in armor and stands. Only the bodies themselves need the new ones.
        foreach (var shape in api.Assets.GetMany("shapes/entity/"))
            if (shape.Location.Domain != "game" || shape.Location.Path.StartsWith(Bodies, StringComparison.Ordinal) && shape.Location.Path.IndexOf('/', Bodies.Length) < 0)
                Rewrite(api, shape, "\"axehit\"", AddToShape);
        if (api.Side == EnumAppSide.Server && api.Assets.TryGet(new AssetLocation("game", "entities/humanoid/player.json")) is { } player)
            Rewrite(api, player, "axehit", AddToPlayer);
    }

    private static void Rewrite(ICoreAPI api, IAsset asset, string marker, System.Func<JObject, bool> change)
    {
        try
        {
            string text = asset.ToText();
            if (text == null || !text.Contains(marker) || text.Contains(Swing)) return;
            var json = JObject.Parse(text);
            if (!change(json)) return;
            asset.Data = Encoding.UTF8.GetBytes(json.ToString());
            asset.IsPatched = true;
        }
        catch (Exception e)
        {
            api.Logger.Error("[hephtech] Could not add the Great Axe's animations to {0}.", asset.Location);
            api.Logger.Error(e);
        }
    }

    private static bool AddToShape(JObject shape)
    {
        if (shape["animations"] is not JArray animations || shape["elements"] is not JArray elements) return false;
        // The game crashes on an animation that moves a part the shape does not have.
        var parts = elements.Descendants().OfType<JProperty>().Where(entry => entry.Name == "name").Select(entry => entry.Value.ToString()).ToHashSet();
        if (!parts.IsSupersetOf(["UpperArmR", "LowerArmR", "ItemAnchor"])) return false;
        bool added = Copy("axehit", Swing);
        Copy("axehit-fp", Swing + "-fp");
        // In first person the axe is held ready, since a shoulder is out of sight.
        Copy("axeready-fp", Rest + "-fp", "Repeat");
        if (added) animations.Add(new JObject
        {
            ["name"] = Rest, ["code"] = Rest, ["quantityframes"] = 30, ["onActivityStopped"] = "EaseOut", ["onAnimationEnd"] = "Repeat",
            ["keyframes"] = new JArray(new JObject
            {
                ["frame"] = 0,
                ["elements"] = new JObject
                {
                    ["UpperArmR"] = Turn(-10.5, -27.1, -13.8), ["LowerArmR"] = Turn(0, 0, -60.9, 1), ["ItemAnchor"] = Turn(44.1, -41.8, -23.1)
                }
            })
        });
        return added;

        bool Copy(string from, string to, string? end = null)
        {
            if (animations.OfType<JObject>().FirstOrDefault(entry => entry["code"]?.ToString() == from)?.DeepClone() is not JObject copy) return false;
            copy["name"] = copy["code"] = to;
            if (end != null) copy["onAnimationEnd"] = end;
            animations.Add(copy);
            return true;
        }
    }

    private static JObject Turn(double x, double y, double z, double up = 0) => new()
    {
        ["offsetX"] = 0, ["offsetY"] = up, ["offsetZ"] = 0, ["rotationX"] = x, ["rotationY"] = y, ["rotationZ"] = z
    };

    private static bool AddToPlayer(JObject player)
    {
        if (player["client"]?["animations"] is not JArray animations) return false;
        // The game divides these frames by the speed of the animation.
        var timing = new JObject { ["soundAtFrame"] = SoundFrame * SwingSpeed, ["damageAtFrame"] = HitFrame * SwingSpeed, ["authorative"] = true };
        animations.Add(Arms(Swing, SwingSpeed, timing));
        animations.Add(Arms(Swing + "-fp", SwingSpeed, (JObject)timing.DeepClone()));
        animations.Add(Arms(Rest, 1, null));
        animations.Add(Arms(Rest + "-fp", 1, null));
        return true;
    }

    private static JObject Arms(string code, float speed, JObject? attributes)
    {
        string[] arms = ["UpperArmR", "LowerArmR", "UpperArmL", "LowerArmL"];
        // At rest the left arm swings freely while walking.
        if (code == Rest) arms = ["UpperArmR", "LowerArmR"];
        var meta = new JObject
        {
            ["code"] = code, ["animation"] = code, ["animationSpeed"] = speed, ["blendMode"] = "Add",
            ["elementWeight"] = new JObject(arms.Select(arm => new JProperty(arm, 20))),
            ["elementBlendMode"] = new JObject(arms.Select(arm => new JProperty(arm, "AddAverage")))
        };
        if (attributes != null) meta["attributes"] = attributes;
        return meta;
    }
}
